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
        int number;
        lock (Calls)
        {
            Calls.Enqueue(request);
            number = Calls.Count;
            MostAtOnce = Math.Max(MostAtOnce, ++_running);
        }

        try
        {
            await Before(number, ct);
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

/// <summary>Trả lời lần lượt theo thứ tự gọi.</summary>
internal sealed class QueueAi : IAiTextClient
{
    private readonly Queue<string> _replies = [];

    public List<AiTextRequest> Calls { get; } = [];

    public Func<int, Task> Before { get; set; } = _ => Task.CompletedTask;

    public void Replies(params string[] replies) => Array.ForEach(replies, _replies.Enqueue);

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        Calls.Add(request);
        await Before(Calls.Count);
        return new AiTextReply(_replies.Dequeue(), AiTextStop.Complete, 100, 1000);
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

        public int? CurrentNumber { get; set; }

        public Dictionary<int, ArticleScore> Scores { get; } = [];

        public (int Number, ReviewDecision Decision, string? Note)? Decided { get; set; }

        public bool IsDecided => Decided is { } d && d.Number == CurrentNumber && d.Decision != ReviewDecision.Pending;

        public ArticleRecord ToRecord()
        {
            var current = Versions.FirstOrDefault(v => v.Number == CurrentNumber);
            return new ArticleRecord(Job, Status, Error, current)
            {
                Review = new ArticleReview(
                    IsDecided ? Decided!.Value.Decision : ReviewDecision.Pending, IsDecided ? Decided!.Value.Note : null,
                    current is null ? null : Scores.GetValueOrDefault(current.Number),
                    current?.Source == ArticleSource.Revised || Versions.Any(v => v.Number > CurrentNumber && v.Source == ArticleSource.Revised)),
            };
        }
    }

    private readonly Dictionary<ArticleKey, Row> _rows = [];

    public WritingSpend Spend { get; set; } = WritingSpend.None;

    public WritingSettings Settings { get; private set; } = WritingSettings.Default;

    public bool FailOnComplete { get; set; }

    public Task<IReadOnlyList<ArticleRecord>> ListAsync(Guid campaignId, CancellationToken ct) => Locked<IReadOnlyList<ArticleRecord>>(() =>
        [.. _rows.Values.OrderBy(r => r.Job.Position).Select(r => r.ToRecord())]);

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
        (row.Status, row.Owner, row.CurrentNumber) = (ArticleStatus.Done, null, saved.Number);
        return saved;
    });

    public ReviewSettings Review { get; private set; } = ReviewSettings.Default;

    public Task<WrittenArticle?> AddVersionAsync(
        Guid campaignId, ArticleKey key, int expected, WrittenArticle article, string prompt, ArticleScore? score, bool makeCurrent, bool onlyUndecided, CancellationToken ct) => Locked(() =>
    {
        if (!_rows.TryGetValue(key, out var row) || row.CurrentNumber != expected || row.Status == ArticleStatus.Writing || (onlyUndecided && row.IsDecided))
        {
            return null;
        }

        var saved = article with { Number = row.Versions.Count + 1 };
        row.Versions.Add(saved);
        if (score is not null)
        {
            row.Scores[saved.Number] = score;
        }

        row.CurrentNumber = makeCurrent ? saved.Number : expected;
        return saved;
    });

    public Task<bool> SaveScoreAsync(Guid campaignId, ArticleKey key, int number, ArticleScore score, CancellationToken ct) => Locked(() =>
    {
        if (!_rows.TryGetValue(key, out var row))
        {
            return false;
        }

        row.Scores[number] = score;
        return true;
    });

    public Task<bool> DecideAsync(Guid campaignId, ArticleKey key, int number, ReviewDecision decision, string? note, CancellationToken ct) => Locked(() =>
    {
        if (!_rows.TryGetValue(key, out var row) || row.CurrentNumber != number)
        {
            return false;
        }

        row.Decided = (number, decision, note);
        return true;
    });

    public Task<ReviewSettings> GetReviewSettingsAsync(Guid campaignId, CancellationToken ct) => Locked(() => Review);

    public Task SaveReviewSettingsAsync(Guid campaignId, ReviewSettings settings, CancellationToken ct) => Locked(() => Review = settings);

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
