using System.Threading.Channels;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Domain;

namespace ContentFactory.ContentGeneration.Application;

/// <summary>Một lần chạy: nhiều luồng lấy bài từ cùng hàng đợi, dùng chung mức trần, thời gian chờ và lý do dừng.</summary>
internal sealed class WritingRun(
    IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock, Guid campaignId, IReadOnlyList<ArticleJob> jobs,
    AiModelChoice model, WritingSettings settings, ChannelWriter<WritingEvent> events, CancellationToken pause, CancellationToken stop)
{
    private const int MaxRetries = 3;
    private const int MaxFailuresInARow = 5;
    private const int MinOutputLimit = 16_000;
    private const int MaxOutputLimit = 64_000;
    private const int MaxErrorLength = 1000;

    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    private readonly Guid _owner = Guid.NewGuid();
    private readonly Lock _gate = new();
    private readonly Queue<ArticleJob> _queue = new(jobs);
    private Dictionary<ArticleKey, WrittenArticle?> _previous = [];
    private CostEstimator _estimator = null!;
    private WritingSpend _spend = WritingSpend.None;
    private long _reservedTokens;
    private decimal _reservedUsd;
    private int _failuresInARow;
    private DateTimeOffset _resumeAt;
    private WritingEnded? _halt;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task ExecuteAsync()
    {
        try
        {
            await repository.SaveSettingsAsync(campaignId, settings with { AiName = model.Name }, CancellationToken.None);
            await repository.EnqueueAsync(campaignId, jobs, Now, CancellationToken.None);
            var articles = await repository.ListAsync(campaignId, CancellationToken.None);
            _previous = articles.ToDictionary(a => a.Job.Key, a => a.Current);
            _estimator = new CostEstimator(articles, model);
            _spend = await repository.GetSpendAsync(campaignId, CancellationToken.None);
            foreach (var job in jobs)
            {
                Report(job, ArticleStatus.Waiting);
            }

            using var finished = new CancellationTokenSource();
            var lease = KeepLeaseAsync(finished.Token);
            await Task.WhenAll(Enumerable.Range(0, Math.Clamp(settings.Parallel, 1, WritingSettings.MaxParallel)).Select(_ => WorkAsync()));
            await finished.CancelAsync();
            await lease;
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

    private async Task WorkAsync()
    {
        while (TakeNext() is { } job)
        {
            var claimed = false;
            try
            {
                claimed = await repository.ClaimAsync(campaignId, job.Key, _owner, Now, Now + ArticleWritingService.Lease, CancellationToken.None);
                if (claimed)
                {
                    Report(job, ArticleStatus.Writing);
                    await WriteAsync(job);
                }
            }
            catch (Exception ex)
            {
                // Lỗi cơ sở dữ liệu: dừng cả lần chạy, vì viết tiếp mà không lưu được là mất tiền.
                Halt(WritingEnd.Halted, $"Không lưu được bài: {ex.Message}");
                if (claimed)
                {
                    await TryReleaseAsync(job);
                }
            }
        }
    }

    private ArticleJob? TakeNext()
    {
        lock (_gate)
        {
            return _halt is null && !pause.IsCancellationRequested && !stop.IsCancellationRequested && _queue.TryDequeue(out var job) ? job : null;
        }
    }

    private async Task WriteAsync(ArticleJob job)
    {
        var limit = Math.Clamp(((job.WordCount ?? 0) * 4) + 8_000, MinOutputLimit, MaxOutputLimit);
        var (calls, retries, extended) = (0, 0, false);
        long input = 0, output = 0;
        var estimated = false;
        while (true)
        {
            if (!await WaitForTurnAsync() || !TryReserve(job, out var reserved))
            {
                await ReleaseAsync(job);
                return;
            }

            AiTextReply reply;
            try
            {
                calls++;
                reply = await ai.GenerateAsync(model, new AiTextRequest(job.System, job.User, limit), stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                Unreserve(reserved);
                await ReleaseAsync(job);
                return;
            }
            catch (AiCallException ex)
            {
                Unreserve(reserved);
                if (ex.Failure == AiFailure.Configuration)
                {
                    Halt(WritingEnd.Halted, ex.Message);
                    await ReleaseAsync(job);
                    return;
                }

                if (ex.Failure == AiFailure.Rejected || retries == MaxRetries)
                {
                    await FailAsync(job, ex.Message);
                    return;
                }

                var delay = ex.RetryAfter ?? FirstDelay * Math.Pow(3, retries);
                if (delay > LongestWait)
                {
                    Halt(WritingEnd.Halted, $"{model.Name} yêu cầu chờ khoảng {Math.Ceiling(delay.TotalMinutes):0} phút mới gọi tiếp được. {ex.Message}");
                    await ReleaseAsync(job);
                    return;
                }

                retries++;
                if (ex.Failure == AiFailure.RateLimited)
                {
                    HoldEveryone(delay);
                }
                else if (!await DelayAsync(delay))
                {
                    await ReleaseAsync(job);
                    return;
                }

                continue;
            }

            Unreserve(reserved);
            var used = (Input: reply.InputTokens ?? CostEstimator.TokensIn(job.System + job.User), Output: reply.OutputTokens ?? CostEstimator.TokensIn(reply.Text));
            var guessed = reply.InputTokens is null || reply.OutputTokens is null;
            (input, output, estimated) = (input + used.Input, output + used.Output, estimated || guessed);
            await SpendAsync(used.Input, used.Output, guessed);

            if (reply.Stop == AiTextStop.Truncated)
            {
                if (extended)
                {
                    await FailAsync(job, "Bài bị cắt giữa chừng dù đã tăng giới hạn. Hãy giảm số từ hoặc đổi AI.");
                    return;
                }

                (extended, limit) = (true, limit * 2);
                continue;
            }

            var article = ArticleText.Parse(reply.Text, job.Social);
            if (reply.Stop == AiTextStop.Refused || article.WordCount == 0)
            {
                await FailAsync(job, reply.Stop == AiTextStop.Refused ? $"{model.Name} từ chối viết bài này." : $"{model.Name} trả về bài rỗng.");
                return;
            }

            var written = new WrittenArticle(
                0, article.Title, article.Meta, article.Body, job.PromptHash, model.Name, model.Model, input, output, estimated, model.InputPrice, model.OutputPrice, calls, Now);
            var saved = await repository.CompleteAsync(campaignId, job.Key, _owner, written, $"{job.System}\n\n{job.User}", CancellationToken.None);
            lock (_gate)
            {
                _failuresInARow = 0;
                _estimator.Learn(job, output);
                if (saved is not null)
                {
                    _previous[job.Key] = saved;
                }
            }

            if (saved is not null)
            {
                Report(job, ArticleStatus.Done);
            }

            return;
        }
    }

    /// <summary>Giữ chỗ chi phí trước khi gọi để nhiều luồng cùng chạy không vượt mức trần.</summary>
    private bool TryReserve(ArticleJob job, out (long Tokens, decimal Usd) reserved)
    {
        lock (_gate)
        {
            var (tokens, usd) = _estimator.For(job);
            reserved = (tokens, usd ?? 0);
            if (_halt is not null)
            {
                return false;
            }

            if ((settings.CapUsd is { } capUsd && _spend.Usd + _reservedUsd + reserved.Usd > capUsd)
                || (settings.CapTokens is { } capTokens && _spend.Tokens + _reservedTokens + tokens > capTokens))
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
        lock (_gate)
        {
            _reservedTokens -= reserved.Tokens;
            _reservedUsd -= reserved.Usd;
        }
    }

    private async Task SpendAsync(long input, long output, bool estimated)
    {
        var usd = CostEstimator.Price(model, input, output);
        lock (_gate)
        {
            _spend = _spend.Add(input + output, usd);
        }

        await repository.AddUsageAsync(campaignId, model.Name, model.Model, input, output, estimated, usd, Now, CancellationToken.None);
    }

    private void HoldEveryone(TimeSpan delay)
    {
        lock (_gate)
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
            lock (_gate)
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

    private void Halt(WritingEnd end, string message)
    {
        lock (_gate)
        {
            _halt ??= new WritingEnded(end, message);
        }
    }

    private async Task FailAsync(ArticleJob job, string error)
    {
        error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        await repository.FailAsync(campaignId, job.Key, _owner, error, CancellationToken.None);
        Report(job, ArticleStatus.Failed, error);
        lock (_gate)
        {
            if (++_failuresInARow >= MaxFailuresInARow)
            {
                _halt ??= new WritingEnded(WritingEnd.Halted, $"{MaxFailuresInARow} bài liên tiếp bị lỗi. Lỗi gần nhất: {error}");
            }
        }
    }

    private async Task ReleaseAsync(ArticleJob job)
    {
        lock (_gate)
        {
            _queue.Enqueue(job);
        }

        await repository.ReleaseAsync(campaignId, job.Key, _owner, CancellationToken.None);
        Report(job, ArticleStatus.Waiting);
    }

    private async Task TryReleaseAsync(ArticleJob job)
    {
        try
        {
            await ReleaseAsync(job);
        }
        catch (Exception)
        {
            // Cơ sở dữ liệu vẫn lỗi: thời hạn giữ bài hết thì bài tự về trạng thái chờ.
        }
    }

    private void Report(ArticleJob job, ArticleStatus status, string? error = null)
    {
        lock (_gate)
        {
            events.TryWrite(new ArticleChanged(new ArticleRecord(job, status, error, _previous.GetValueOrDefault(job.Key)), _spend));
        }
    }

    private async Task KeepLeaseAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ArticleWritingService.Lease / 3, clock);
        while (true)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(ct))
                {
                    return;
                }

                await repository.RenewAsync(_owner, Now + ArticleWritingService.Lease, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception)
            {
                // Mất kết nối tạm thời: lần sau gia hạn tiếp.
            }
        }
    }
}
