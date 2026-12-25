using System.Collections.Concurrent;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.ContentGeneration.Tests;

/// <summary>Mỗi lần chờ làm đồng hồ nhảy tới lúc hết chờ; hẹn giờ lặp lại không chạy.</summary>
internal sealed class JumpingClock : TimeProvider
{
    private readonly Lock _gate = new();
    private DateTimeOffset _now = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    public List<TimeSpan> Waits { get; } = [];

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (period == Timeout.InfiniteTimeSpan)
        {
            lock (_gate)
            {
                Waits.Add(dueTime);
                _now += dueTime;
            }

            ThreadPool.QueueUserWorkItem(_ => callback(state));
        }

        return new NoTimer();
    }

    private sealed class NoTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

/// <summary>Trả lời theo kịch bản của từng bài (nhận ra bài qua phần user); hết kịch bản thì trả bài tốt.</summary>
internal sealed class ScriptedAi : IAiTextClient, IEnabledAiModels
{
    public static readonly AiTextReply Good = new("# Tiêu đề\nMeta description: mô tả\n\nNội dung bài viết", AiTextStop.Complete, 100, 1000);

    private int _running;

    public ConcurrentDictionary<string, Queue<Func<AiTextReply>>> Scripts { get; } = [];

    public ConcurrentQueue<AiTextRequest> Calls { get; } = [];

    public int MostAtOnce { get; private set; }

    /// <summary>Chạy trước mỗi câu trả lời, nhận số thứ tự lần gọi (từ 1).</summary>
    public Func<int, CancellationToken, Task> Before { get; set; } = (_, _) => Task.CompletedTask;

    public void Script(string user, params Func<AiTextReply>[] replies) => Scripts[user] = new(replies);

    public static Func<AiTextReply> Error(AiFailure failure, TimeSpan? retryAfter = null) => () => throw new AiCallException(failure, $"lỗi {failure}", retryAfter);

    public List<AiModelChoice> Models { get; } = [];

    public IReadOnlyList<AiModelChoice> ListEnabled() => [.. Models];

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        lock (Calls)
        {
            Calls.Enqueue(request);
            MostAtOnce = Math.Max(MostAtOnce, ++_running);
        }

        try
        {
            await Before(Calls.Count, ct);
            return Scripts.TryGetValue(request.User, out var script) && script.TryDequeue(out var reply) ? reply() : Good;
        }
        finally
        {
            lock (Calls)
            {
                _running--;
            }
        }
    }
}

internal sealed class MemoryRepository : IWrittenArticleRepository
{
    private sealed class Row
    {
        public required ArticleJob Job { get; set; }

        public ArticleStatus Status { get; set; }

        public string? Error { get; set; }

        public Guid? Owner { get; set; }

        public DateTime Until { get; set; }

        public List<WrittenArticle> Versions { get; } = [];
    }

    private readonly Dictionary<ArticleKey, Row> _rows = [];

    public WritingSpend Spend { get; set; } = WritingSpend.None;

    public WritingSettings Settings { get; private set; } = WritingSettings.Default;

    public bool FailOnComplete { get; set; }

    public Task<IReadOnlyList<ArticleRecord>> ListAsync(Guid campaignId, CancellationToken ct) => Locked<IReadOnlyList<ArticleRecord>>(() =>
        [.. _rows.Values.OrderBy(r => r.Job.Position).Select(r => new ArticleRecord(r.Job, r.Status, r.Error, r.Versions.LastOrDefault()))]);

    public Task<WritingSpend> GetSpendAsync(Guid campaignId, CancellationToken ct) => Locked(() => Spend);

    public Task<WritingSettings> GetSettingsAsync(Guid campaignId, CancellationToken ct) => Locked(() => Settings);

    public Task SaveSettingsAsync(Guid campaignId, WritingSettings settings, CancellationToken ct) => Locked(() => Settings = settings);

    public Task EnqueueAsync(Guid campaignId, IReadOnlyList<ArticleJob> jobs, DateTime now, CancellationToken ct) => Locked(() =>
    {
        foreach (var job in jobs)
        {
            var row = _rows.TryGetValue(job.Key, out var old) ? old : _rows[job.Key] = new Row { Job = job };
            if (row.Status != ArticleStatus.Writing || row.Until < now)
            {
                (row.Job, row.Status, row.Error, row.Owner) = (job, ArticleStatus.Waiting, null, null);
            }
        }

        return 0;
    });

    public Task<bool> ClaimAsync(Guid campaignId, ArticleKey key, Guid owner, DateTime now, DateTime until, CancellationToken ct) => Locked(() =>
    {
        if (!_rows.TryGetValue(key, out var row) || (row.Status != ArticleStatus.Waiting && !(row.Status == ArticleStatus.Writing && row.Until < now)))
        {
            return false;
        }

        (row.Status, row.Owner, row.Until) = (ArticleStatus.Writing, owner, until);
        return true;
    });

    public Task RenewAsync(Guid owner, DateTime until, CancellationToken ct) => Task.CompletedTask;

    public Task ReleaseAsync(Guid campaignId, ArticleKey key, Guid owner, CancellationToken ct) => End(key, owner, ArticleStatus.Waiting, null);

    public Task FailAsync(Guid campaignId, ArticleKey key, Guid owner, string error, CancellationToken ct) => End(key, owner, ArticleStatus.Failed, error);

    public Task<WrittenArticle?> CompleteAsync(Guid campaignId, ArticleKey key, Guid owner, WrittenArticle article, string prompt, CancellationToken ct) => Locked(() =>
    {
        if (FailOnComplete)
        {
            throw new InvalidOperationException("mất kết nối");
        }

        if (!_rows.TryGetValue(key, out var row) || row.Owner != owner)
        {
            return null;
        }

        var saved = article with { Number = row.Versions.Count + 1 };
        row.Versions.Add(saved);
        (row.Status, row.Owner) = (ArticleStatus.Done, null);
        return saved;
    });

    public Task AddUsageAsync(Guid campaignId, string aiName, string model, long inputTokens, long outputTokens, bool estimated, decimal? usd, DateTime now, CancellationToken ct) =>
        Locked(() => Spend = Spend.Add(inputTokens + outputTokens, usd));

    public Task<bool> HasLiveWriterAsync(Guid campaignId, DateTime now, CancellationToken ct) => Locked(() => _rows.Values.Any(r => r.Status == ArticleStatus.Writing && r.Until >= now));

    public Task<int> CountWrittenAsync(Guid campaignId, Guid? topicId, CancellationToken ct) =>
        Locked(() => _rows.Values.Count(r => r.Versions.Count > 0 && (topicId is null || r.Job.Key.TopicId == topicId)));

    public Task DeleteAsync(Guid campaignId, Guid? topicId, CancellationToken ct) => Locked(() =>
    {
        foreach (var key in _rows.Keys.Where(k => topicId is null || k.TopicId == topicId).ToList())
        {
            _rows.Remove(key);
        }

        return 0;
    });

    public Task<IReadOnlyList<WrittenArticle>> ListVersionsAsync(Guid campaignId, ArticleKey key, CancellationToken ct) =>
        Locked<IReadOnlyList<WrittenArticle>>(() => [.. _rows[key].Versions.AsEnumerable().Reverse()]);

    private Task End(ArticleKey key, Guid owner, ArticleStatus status, string? error) => Locked(() =>
    {
        if (_rows.TryGetValue(key, out var row) && row.Owner == owner)
        {
            (row.Status, row.Error, row.Owner) = (status, error, null);
        }

        return 0;
    });

    private Task<T> Locked<T>(Func<T> action)
    {
        lock (_rows)
        {
            return Task.FromResult(action());
        }
    }
}
