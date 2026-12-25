using ContentFactory.Ai;

namespace ContentFactory.ContentGeneration.Application;

/// <summary>Bản này do đâu mà có.</summary>
public enum ArticleSource
{
    Written,

    /// <summary>AI sửa theo lỗi văn phong đã chấm.</summary>
    Revised,

    /// <summary>AI viết lại theo ghi chú trả lại của người dùng.</summary>
    Reworked,

    /// <summary>Người dùng sửa tay.</summary>
    Edited,
}

public enum ReviewDecision
{
    Pending,
    Approved,
    Returned,
}

public enum StyleAspect
{
    Address,
    Tone,
    Sentences,
    Opening,
    Closing,
    Headings,
    PreferredWords,
    AvoidWords,
}

public enum StyleVerdict
{
    Met,
    Slight,
    Wrong,
}

/// <summary>Bộ quy tắc để chấm; chỉ gồm mục có nội dung.</summary>
public sealed record ReviewGuide(IReadOnlyList<KeyValuePair<StyleAspect, string>> Rules, string Examples)
{
    /// <summary>Quy tắc đổi thì dấu này đổi.</summary>
    public string Hash => PromptFingerprint.Of(string.Join('\0', Rules.Select(r => $"{r.Key}={r.Value}")), Examples);
}

/// <summary><see cref="Quote"/>: câu có thật trong bài; null khi lỗi là thiếu một thứ gì đó.</summary>
public sealed record StyleIssue(string? Quote, string Fix);

public sealed record StyleFinding(StyleAspect Aspect, StyleVerdict Verdict, IReadOnlyList<StyleIssue> Issues);

/// <param name="Claims">Giá, số liệu, chính sách có trong bài mà yêu cầu viết không cung cấp.</param>
public sealed record ArticleScore(int Points, IReadOnlyList<StyleFinding> Findings, IReadOnlyList<string> Claims, string GuideHash, string AiName, DateTime CreatedAt);

/// <summary>Điểm và quyết định của bản đang dùng.</summary>
/// <param name="AutoRevised">AI đã sửa bản này một lần rồi, dù bản sửa có được dùng hay không.</param>
public sealed record ArticleReview(ReviewDecision Decision, string? Note, ArticleScore? Score, bool AutoRevised)
{
    public static readonly ArticleReview None = new(ReviewDecision.Pending, null, null, false);
}

/// <param name="Threshold">Dưới điểm này thì AI sửa một lần; 0 là không sửa.</param>
public sealed record ReviewSettings(string? AiName, int Threshold, bool AfterWriting)
{
    public const int DefaultThreshold = 80;

    public static readonly ReviewSettings Default = new(null, DefaultThreshold, false);
}

/// <summary>Bài đang được chấm hoặc sửa (<see cref="Activity"/>), hoặc vừa không chấm được (<see cref="Error"/>); cả hai null là đã xong.</summary>
public sealed record ReviewProgress(ArticleKey Key, string? Activity, string? Error, WritingSpend Spend) : WritingEvent;

public interface IArticleReviewService
{
    /// <summary>Bài cần AI chấm hoặc sửa ở lần bấm này: chưa duyệt, chưa có điểm hoặc dưới ngưỡng mà chưa được sửa lần nào.</summary>
    bool NeedsReview(ArticleRecord article, int threshold);

    /// <summary>Ít nhất: bài nào cũng đạt ngay. Nhiều nhất: bài nào cũng phải sửa rồi chấm lại.</summary>
    (WritingEstimate Least, WritingEstimate Most) Estimate(IReadOnlyList<ArticleRecord> articles, ReviewGuide guide, AiModelChoice model, int threshold);

    /// <summary>Chấm, sửa tối đa một lần rồi chấm lại. Mục cuối luôn là <see cref="WritingEnded"/>.</summary>
    /// <param name="again">Chấm lại cả bài đã có điểm.</param>
    IAsyncEnumerable<WritingEvent> ReviewAsync(
        Guid campaignId, IReadOnlyList<ArticleRecord> articles, ReviewGuide guide, AiModelChoice model, WritingSettings settings, ReviewSettings review, bool again,
        CancellationToken pause, CancellationToken stop);

    /// <summary>Viết lại các bài bị trả theo ghi chú. Mục cuối luôn là <see cref="WritingEnded"/>.</summary>
    IAsyncEnumerable<WritingEvent> ReworkAsync(
        Guid campaignId, IReadOnlyList<ArticleRecord> articles, AiModelChoice model, WritingSettings settings, CancellationToken pause, CancellationToken stop);

    /// <returns>False khi bản này không còn là bản đang dùng.</returns>
    Task<bool> DecideAsync(Guid campaignId, ArticleKey key, int number, ReviewDecision decision, string? note, CancellationToken ct);

    /// <summary>Lưu bản người dùng sửa thành phiên bản mới.</summary>
    /// <returns>Null khi bài đã có bản mới hơn hoặc đang được viết.</returns>
    Task<WrittenArticle?> EditAsync(Guid campaignId, ArticleKey key, WrittenArticle original, string? title, string? meta, string body, CancellationToken ct);

    Task SaveSettingsAsync(Guid campaignId, ReviewSettings settings, CancellationToken ct);

    /// <summary>Chấm một bài mẫu bằng chính bộ quy tắc rút ra từ nó.</summary>
    /// <exception cref="AiException">AI lỗi hoặc trả lời không đọc được.</exception>
    Task<ArticleScore> JudgeSampleAsync(string text, ReviewGuide guide, AiModelChoice model, CancellationToken ct);
}
