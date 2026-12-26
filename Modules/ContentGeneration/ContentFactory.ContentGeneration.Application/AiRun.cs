using System.Threading.Channels;
using ContentFactory.Ai;

namespace ContentFactory.ContentGeneration.Application;

/// <summary>Kết quả một lần gọi AI kể cả các lần thử lại. Không có trả lời lẫn lỗi nghĩa là phải bỏ dở vì tạm dừng, dừng hoặc chạm trần.</summary>
internal sealed record AiOutcome(AiTextReply? Reply, string? Error, long Input, long Output, bool Estimated, int Calls);

/// <summary>Phần chung của mọi lần chạy: nhiều luồng lấy việc từ một hàng đợi, dùng chung mức trần, thời gian chờ và lý do dừng.</summary>
internal abstract class AiRun<TItem>(
    IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock, Guid campaignId, IReadOnlyList<TItem> items,
    WritingSettings settings, ChannelWriter<WritingEvent> events, CancellationToken pause, CancellationToken stop)
    where TItem : class
{
    private const int MaxRetries = 3;
    private const int MaxFailuresInARow = 5;

    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    private readonly Queue<TItem> _queue = new(items);
    private long _reservedTokens;
    private decimal _reservedUsd;
    private int _failuresInARow;
    private DateTimeOffset _resumeAt;
    private WritingEnded? _halt;

    protected Lock Gate { get; } = new();

    protected IWrittenArticleRepository Repository => repository;

    protected Guid CampaignId => campaignId;

    protected ChannelWriter<WritingEvent> Events => events;

    protected TimeProvider Clock => clock;

    protected WritingSpend Spend { get; private set; } = WritingSpend.None;

    protected DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task ExecuteAsync()
    {
        try
        {
            Spend = await repository.GetSpendAsync(campaignId, CancellationToken.None);
            await PrepareAsync();
            await Task.WhenAll(Enumerable.Range(0, Math.Clamp(settings.Parallel, 1, WritingSettings.MaxParallel)).Select(_ => WorkAsync()));
            await CleanUpAsync();
            events.TryWrite(_halt ?? new WritingEnded(_queue.Count > 0 ? WritingEnd.Paused : WritingEnd.Finished, null));
        }
        catch (Exception ex)
        {
            events.TryWrite(new WritingEnded(WritingEnd.Halted, $"Không đọc hoặc lưu được bài: {ex.Message}"));
        }
        finally
        {
            events.TryComplete();
        }
    }

    protected abstract Task PrepareAsync();

    protected virtual Task CleanUpAsync() => Task.CompletedTask;

    protected abstract Task ProcessAsync(TItem item);

    private async Task WorkAsync()
    {
        while (TakeNext() is { } item)
        {
            try
            {
                await ProcessAsync(item);
            }
            catch (Exception ex)
            {
                // Lỗi cơ sở dữ liệu: dừng cả lần chạy, vì gọi AI tiếp mà không lưu được là mất tiền.
                HaltOnStorageError(ex);
            }
        }
    }

    private TItem? TakeNext()
    {
        lock (Gate)
        {
            return _halt is null && !pause.IsCancellationRequested && !stop.IsCancellationRequested && _queue.TryDequeue(out var item) ? item : null;
        }
    }

    /// <summary>Trả việc bỏ dở về hàng đợi.</summary>
    protected void Requeue(TItem item)
    {
        lock (Gate)
        {
            _queue.Enqueue(item);
        }
    }

    protected async Task<AiOutcome> CallAsync(AiModelChoice model, AiTextRequest request, Func<(long Tokens, decimal? Usd)> estimate)
    {
        var (calls, retries) = (0, 0);
        while (true)
        {
            if (!await WaitForTurnAsync() || !TryReserve(estimate, out var reserved))
            {
                return Dropped();
            }

            AiTextReply reply;
            try
            {
                calls++;
                reply = await ai.GenerateAsync(model, request, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                Unreserve(reserved);
                return Dropped();
            }
            catch (AiCallException ex)
            {
                Unreserve(reserved);
                if (ex.Failure == AiFailure.Configuration)
                {
                    Halt(WritingEnd.Halted, ex.Message);
                    return Dropped();
                }

                if (ex.Failure == AiFailure.Rejected || retries == MaxRetries)
                {
                    return new AiOutcome(null, ex.Message, 0, 0, false, calls);
                }

                var delay = ex.RetryAfter ?? FirstDelay * Math.Pow(3, retries);
                if (delay > LongestWait)
                {
                    Halt(WritingEnd.Halted, $"{model.Name} yêu cầu chờ khoảng {Math.Ceiling(delay.TotalMinutes):0} phút mới gọi tiếp được. {ex.Message}");
                    return Dropped();
                }

                retries++;
                events.TryWrite(new WritingRetry(ex.Message, delay));
                if (ex.Failure == AiFailure.RateLimited)
                {
                    HoldEveryone(delay);
                }
                else if (!await DelayAsync(delay))
                {
                    return Dropped();
                }

                continue;
            }

            Unreserve(reserved);
            var input = reply.InputTokens ?? CostEstimator.TokensIn(request.System + request.User);
            var output = reply.OutputTokens ?? CostEstimator.TokensIn(reply.Text);
            var guessed = reply.InputTokens is null || reply.OutputTokens is null;
            await SpendAsync(model, input, output, guessed);
            return new AiOutcome(reply, null, input, output, guessed, calls);
        }

        AiOutcome Dropped() => new(null, null, 0, 0, false, calls);
    }

    protected void Succeeded()
    {
        lock (Gate)
        {
            _failuresInARow = 0;
        }
    }

    protected void Failed(string error)
    {
        lock (Gate)
        {
            if (++_failuresInARow >= MaxFailuresInARow)
            {
                _halt ??= new WritingEnded(WritingEnd.Halted, $"{MaxFailuresInARow} bài liên tiếp bị lỗi. Lỗi gần nhất: {error}");
            }
        }
    }

    /// <summary>Giữ chỗ chi phí trước khi gọi để nhiều luồng cùng chạy không vượt mức trần.</summary>
    private bool TryReserve(Func<(long Tokens, decimal? Usd)> estimate, out (long Tokens, decimal Usd) reserved)
    {
        lock (Gate)
        {
            var (tokens, usd) = estimate();
            reserved = (tokens, usd ?? 0);
            if (_halt is not null)
            {
                return false;
            }

            if ((settings.CapUsd is { } capUsd && Spend.Usd + _reservedUsd + reserved.Usd > capUsd)
                || (settings.CapTokens is { } capTokens && Spend.Tokens + _reservedTokens + tokens > capTokens))
            {
                _halt = new WritingEnded(WritingEnd.CapReached, "Bài tiếp theo dự kiến vượt mức trần chi phí. Tăng mức trần rồi chạy tiếp.");
                return false;
            }

            _reservedTokens += reserved.Tokens;
            _reservedUsd += reserved.Usd;
            return true;
        }
    }

    private void Unreserve((long Tokens, decimal Usd) reserved)
    {
        lock (Gate)
        {
            _reservedTokens -= reserved.Tokens;
            _reservedUsd -= reserved.Usd;
        }
    }

    private async Task SpendAsync(AiModelChoice model, long input, long output, bool estimated)
    {
        var usd = CostEstimator.Price(model, input, output);
        lock (Gate)
        {
            Spend = Spend.Add(input + output, usd);
        }

        await repository.AddUsageAsync(campaignId, model.Name, model.Model, input, output, estimated, usd, Now, CancellationToken.None);
    }

    private void HoldEveryone(TimeSpan delay)
    {
        lock (Gate)
        {
            var until = clock.GetUtcNow() + delay;
            _resumeAt = until > _resumeAt ? until : _resumeAt;
        }
    }

    /// <returns>False khi phải bỏ bài vì tạm dừng hoặc dừng.</returns>
    private async Task<bool> WaitForTurnAsync()
    {
        while (true)
        {
            TimeSpan wait;
            lock (Gate)
            {
                if (_halt is not null)
                {
                    return false;
                }

                wait = _resumeAt - clock.GetUtcNow();
            }

            if (wait <= TimeSpan.Zero)
            {
                return !stop.IsCancellationRequested;
            }

            if (!await DelayAsync(wait))
            {
                return false;
            }
        }
    }

    private async Task<bool> DelayAsync(TimeSpan delay)
    {
        using var either = CancellationTokenSource.CreateLinkedTokenSource(pause, stop);
        try
        {
            await Task.Delay(delay, clock, either.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    protected void HaltOnStorageError(Exception ex) => Halt(WritingEnd.Halted, $"Không lưu được bài: {ex.Message}");

    protected void Halt(WritingEnd end, string message)
    {
        lock (Gate)
        {
            _halt ??= new WritingEnded(end, message);
        }
    }
}
