using System.Threading.Channels;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Domain;

namespace ContentFactory.ContentGeneration.Application;

/// <summary>Lần chạy viết bài: giữ chỗ từng bài trong kho để hai cửa sổ không viết cùng một bài.</summary>
internal sealed class WritingRun(
    IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock, Guid campaignId, IReadOnlyList<ArticleJob> jobs,
    AiModelChoice model, WritingSettings settings, ChannelWriter<WritingEvent> events, CancellationToken pause, CancellationToken stop)
    : AiRun<ArticleJob>(repository, ai, clock, campaignId, jobs, settings, events, pause, stop)
{
    private const int MinOutputLimit = 16_000;
    private const int MaxOutputLimit = 64_000;
    private const int MaxErrorLength = 1000;

    private readonly Guid _owner = Guid.NewGuid();
    private readonly IReadOnlyList<ArticleJob> _jobs = jobs;
    private readonly WritingSettings _settings = settings;
    private readonly CancellationTokenSource _finished = new();
    private Dictionary<ArticleKey, ArticleRecord> _known = [];
    private CostEstimator _estimator = null!;
    private Task _lease = Task.CompletedTask;

    protected override async Task PrepareAsync()
    {
        await Repository.SaveSettingsAsync(CampaignId, _settings with { AiName = model.Name }, CancellationToken.None);
        await Repository.EnqueueAsync(CampaignId, _jobs, Now, CancellationToken.None);
        var articles = await Repository.ListAsync(CampaignId, CancellationToken.None);
        _known = articles.ToDictionary(a => a.Job.Key);
        _estimator = new CostEstimator(articles, model);
        foreach (var job in _jobs)
        {
            Report(job, ArticleStatus.Waiting);
        }

        _lease = KeepLeaseAsync(_finished.Token);
    }

    protected override async Task CleanUpAsync()
    {
        await _finished.CancelAsync();
        await _lease;
        _finished.Dispose();
    }

    protected override async Task ProcessAsync(ArticleJob job)
    {
        if (!await Repository.ClaimAsync(CampaignId, job.Key, _owner, Now, Now + ArticleWritingService.Lease, CancellationToken.None))
        {
            return;
        }

        try
        {
            Report(job, ArticleStatus.Writing);
            await WriteAsync(job);
        }
        catch (Exception ex)
        {
            // Dừng trước khi trả bài về hàng đợi, để luồng khác không nhận lại và tốn tiền lần nữa.
            HaltOnStorageError(ex);
            await TryReleaseAsync(job);
        }
    }

    private async Task WriteAsync(ArticleJob job)
    {
        var limit = Math.Clamp(((job.WordCount ?? 0) * 4) + 8_000, MinOutputLimit, MaxOutputLimit);
        long input = 0, output = 0;
        var (calls, estimated, extended) = (0, false, false);
        while (true)
        {
            var outcome = await CallAsync(model, new AiTextRequest(job.System, job.User, limit), () => _estimator.For(job));
            (input, output, calls, estimated) = (input + outcome.Input, output + outcome.Output, calls + outcome.Calls, estimated || outcome.Estimated);
            if (outcome.Reply is not { } reply)
            {
                await (outcome.Error is { } error ? FailAsync(job, error) : ReleaseAsync(job));
                return;
            }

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
            var saved = await Repository.CompleteAsync(CampaignId, job.Key, _owner, written, $"{job.System}\n\n{job.User}", CancellationToken.None);
            Succeeded();
            lock (Gate)
            {
                _estimator.Learn(job, output);
                if (saved is not null)
                {
                    // Bản mới: điểm và quyết định duyệt của bản trước không còn đúng.
                    _known[job.Key] = new ArticleRecord(job, ArticleStatus.Done, null, saved);
                }
            }

            if (saved is not null)
            {
                Report(job, ArticleStatus.Done);
            }

            return;
        }
    }

    private async Task FailAsync(ArticleJob job, string error)
    {
        error = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
        await Repository.FailAsync(CampaignId, job.Key, _owner, error, CancellationToken.None);
        Report(job, ArticleStatus.Failed, error);
        Failed(error);
    }

    private async Task ReleaseAsync(ArticleJob job)
    {
        Requeue(job);
        await Repository.ReleaseAsync(CampaignId, job.Key, _owner, CancellationToken.None);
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
        lock (Gate)
        {
            var known = _known.GetValueOrDefault(job.Key);
            Events.TryWrite(new ArticleChanged(new ArticleRecord(job, status, error, known?.Current) { Review = known?.Review ?? ArticleReview.None }, Spend));
        }
    }

    private async Task KeepLeaseAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(ArticleWritingService.Lease / 3, Clock);
        while (true)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(ct))
                {
                    return;
                }

                await Repository.RenewAsync(_owner, Now + ArticleWritingService.Lease, ct);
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
