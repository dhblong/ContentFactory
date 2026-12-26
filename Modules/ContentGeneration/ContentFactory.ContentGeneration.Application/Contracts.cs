using ContentFactory.Ai;

namespace ContentFactory.ContentGeneration.Application;

public enum ArticleStatus
{
    Waiting,
    Writing,
    Done,
    Failed,
}

/// <summary>Bài thuộc chủ đề nào, biến thể thứ mấy (đếm từ 0).</summary>
public readonly record struct ArticleKey(Guid TopicId, int Variant);

/// <summary>Một bài cần viết cùng prompt đã ghép.</summary>
public sealed record ArticleJob(ArticleKey Key, int Position, string System, string User, string? MainKeyword, int? WordCount, bool Social)
{
    /// <summary>Prompt đổi thì dấu này đổi.</summary>
    public string PromptHash => PromptFingerprint.Of(System, User);
}

/// <summary>Bản đã viết xong đang dùng.</summary>
public sealed record WrittenArticle(
    int Number, string? Title, string? Meta, string Body, string PromptHash, string AiName, string Model,
    long InputTokens, long OutputTokens, bool TokensEstimated, decimal? InputPrice, decimal? OutputPrice, int Attempts, DateTime CreatedAt)
{
    public ArticleSource Source { get; init; }

    public string Markdown => new Domain.ArticleText(Title, Meta, Body).ToMarkdown();

    /// <summary>Số dấu [CẦN KIỂM TRA] còn trong bài.</summary>
    public int ToVerify => Domain.ArticleChecks.CountToVerify(new Domain.ArticleText(Title, Meta, Body));

    public int Words => Domain.ArticleText.CountWords(Body);
}

public sealed record ArticleRecord(ArticleJob Job, ArticleStatus Status, string? Error, WrittenArticle? Current)
{
    public ArticleReview Review { get; init; } = ArticleReview.None;
}

/// <summary>Đã dùng của cả chiến dịch, gồm lần gọi lỗi có báo token. <see cref="UnpricedTokens"/>: phần viết khi chưa nhập giá.</summary>
public sealed record WritingSpend(long Tokens, decimal Usd, long UnpricedTokens)
{
    public static readonly WritingSpend None = new(0, 0, 0);

    public WritingSpend Add(long tokens, decimal? usd) => new(Tokens + tokens, Usd + (usd ?? 0), UnpricedTokens + (usd is null ? tokens : 0));
}

/// <summary>Lựa chọn của lần chạy gần nhất ở chiến dịch này.</summary>
public sealed record WritingSettings(string? AiName, int Parallel, decimal? CapUsd, long? CapTokens)
{
    public const int DefaultParallel = 3;
    public const int MaxParallel = 10;

    public static readonly WritingSettings Default = new(null, DefaultParallel, null, null);
}

public sealed record WritingState(IReadOnlyList<ArticleRecord> Articles, WritingSpend Spend, WritingSettings Settings)
{
    public ReviewSettings Review { get; init; } = ReviewSettings.Default;
}

/// <summary><see cref="Usd"/> null khi AI chưa có giá.</summary>
public sealed record WritingEstimate(long Tokens, decimal? Usd);

public enum WritingEnd
{
    /// <summary>Không còn bài chờ trong lần chạy này.</summary>
    Finished,

    Paused,

    CapReached,

    /// <summary>Sai key, hết tiền, AI bắt chờ quá lâu, nhiều bài lỗi liền nhau hoặc không lưu được.</summary>
    Halted,
}

public abstract record WritingEvent;

public sealed record ArticleChanged(ArticleRecord Article, WritingSpend Spend) : WritingEvent;

/// <summary>AI bận hoặc mất mạng; app tự gọi lại sau khoảng chờ này.</summary>
public sealed record WritingRetry(string Error, TimeSpan Delay) : WritingEvent;

public sealed record WritingEnded(WritingEnd End, string? Message) : WritingEvent;

/// <summary>Chữ mở đầu của các lưu ý mà nơi khác cần nhận ra.</summary>
public static class ArticleNotes
{
    public const string Duplicate = "Trùng nhiều với bài";
}

public interface IArticleWritingService
{
    IReadOnlyList<AiModelChoice> ListAiModels();

    Task<WritingState> GetAsync(Guid campaignId, CancellationToken ct);

    WritingEstimate Estimate(WritingState state, IReadOnlyList<ArticleJob> jobs, AiModelChoice model);

    /// <summary>Điều nên xem lại của từng bài đã có nội dung, gồm cả trùng nhau giữa các bài đã đưa vào. Không gọi AI.</summary>
    IReadOnlyDictionary<ArticleKey, IReadOnlyList<string>> Check(IReadOnlyList<ArticleRecord> articles);

    /// <summary>Viết các bài đã cho, mỗi bài lưu ngay khi xong. Mục cuối luôn là <see cref="WritingEnded"/>.</summary>
    /// <param name="pause">Không nhận bài mới, viết nốt bài đang dở.</param>
    /// <param name="stop">Bỏ cả bài đang dở; bài đó về trạng thái chờ.</param>
    IAsyncEnumerable<WritingEvent> WriteAsync(
        Guid campaignId, IReadOnlyList<ArticleJob> jobs, AiModelChoice model, WritingSettings settings, CancellationToken pause, CancellationToken stop);

    /// <summary>Đang có cửa sổ app nào đó viết bài của chiến dịch này.</summary>
    Task<bool> IsBeingWrittenAsync(Guid campaignId, CancellationToken ct);

    /// <summary>Số bài đã có nội dung; <paramref name="topicId"/> null là cả chiến dịch.</summary>
    Task<int> CountWrittenAsync(Guid campaignId, Guid? topicId, CancellationToken ct);

    Task DeleteAsync(Guid campaignId, Guid? topicId, CancellationToken ct);

    Task<IReadOnlyList<WrittenArticle>> ListVersionsAsync(Guid campaignId, ArticleKey key, CancellationToken ct);
}

public interface IWrittenArticleRepository
{
    Task<IReadOnlyList<ArticleRecord>> ListAsync(Guid campaignId, CancellationToken ct);

    Task<WritingSpend> GetSpendAsync(Guid campaignId, CancellationToken ct);

    Task<WritingSettings> GetSettingsAsync(Guid campaignId, CancellationToken ct);

    Task SaveSettingsAsync(Guid campaignId, WritingSettings settings, CancellationToken ct);

    /// <summary>Đưa bài về trạng thái chờ với prompt mới, trừ bài đang được viết ở nơi khác.</summary>
    Task EnqueueAsync(Guid campaignId, IReadOnlyList<ArticleJob> jobs, DateTime now, CancellationToken ct);

    /// <returns>False khi bài không còn chờ: cửa sổ khác đã nhận, hoặc bài đã bị xóa.</returns>
    Task<bool> ClaimAsync(Guid campaignId, ArticleKey key, Guid owner, DateTime now, DateTime until, CancellationToken ct);

    Task RenewAsync(Guid owner, DateTime until, CancellationToken ct);

    Task ReleaseAsync(Guid campaignId, ArticleKey key, Guid owner, CancellationToken ct);

    Task FailAsync(Guid campaignId, ArticleKey key, Guid owner, string error, CancellationToken ct);

    /// <returns>Bản vừa lưu với số thứ tự, hoặc null khi bài đã bị xóa trong lúc viết.</returns>
    Task<WrittenArticle?> CompleteAsync(Guid campaignId, ArticleKey key, Guid owner, WrittenArticle article, string prompt, CancellationToken ct);

    /// <summary>Thêm phiên bản không qua hàng đợi viết: bản AI sửa hoặc bản người dùng sửa.</summary>
    /// <param name="expected">Bản đã đọc; bản đang dùng khác số này thì không lưu.</param>
    /// <param name="onlyUndecided">Không lưu khi người dùng đã duyệt hoặc trả lại bản đang dùng.</param>
    /// <returns>Null khi bài đã đổi, đã xóa hoặc đang được viết.</returns>
    Task<WrittenArticle?> AddVersionAsync(
        Guid campaignId, ArticleKey key, int expected, WrittenArticle article, string prompt, ArticleScore? score, bool makeCurrent, bool onlyUndecided, CancellationToken ct);

    /// <returns>False khi phiên bản không còn.</returns>
    Task<bool> SaveScoreAsync(Guid campaignId, ArticleKey key, int number, ArticleScore score, CancellationToken ct);

    /// <returns>False khi <paramref name="number"/> không còn là bản đang dùng.</returns>
    Task<bool> DecideAsync(Guid campaignId, ArticleKey key, int number, ReviewDecision decision, string? note, CancellationToken ct);

    Task<ReviewSettings> GetReviewSettingsAsync(Guid campaignId, CancellationToken ct);

    Task SaveReviewSettingsAsync(Guid campaignId, ReviewSettings settings, CancellationToken ct);

    Task AddUsageAsync(Guid campaignId, string aiName, string model, long inputTokens, long outputTokens, bool estimated, decimal? usd, DateTime now, CancellationToken ct);

    Task<bool> HasLiveWriterAsync(Guid campaignId, DateTime now, CancellationToken ct);

    Task<int> CountWrittenAsync(Guid campaignId, Guid? topicId, CancellationToken ct);

    Task DeleteAsync(Guid campaignId, Guid? topicId, CancellationToken ct);

    Task<IReadOnlyList<WrittenArticle>> ListVersionsAsync(Guid campaignId, ArticleKey key, CancellationToken ct);
}

internal static class PromptFingerprint
{
    private static readonly BuildingBlocks.Hashing.Sha256ContentHasher Hasher = new();

    public static string Of(string system, string user) => Hasher.Hash($"{system}\0{user}");
}
