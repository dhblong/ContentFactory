using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Campaigns.Domain;

/// <summary>Người đọc tìm bài này để làm gì; quyết định kiểu bài.</summary>
public enum ArticleIntent
{
    Learn,
    Ideas,
    Compare,
    Buy,
}

/// <summary>Kế hoạch của một bài cần viết. Chủ đề nhập tay chưa có kế hoạch.</summary>
public sealed record ArticlePlan(
    string? MainKeyword,
    IReadOnlyList<string> SecondaryKeywords,
    ArticleIntent Intent,
    string? Reader,
    int WordCount,
    string? Notes)
{
    public const int MaxKeywordLength = 200;
    public const int MaxSecondaryKeywords = 500;
    public const int MaxReaderLength = 500;
    public const int MaxNotesLength = 2000;
    public const int MinWords = 100;
    public const int MaxWords = 10_000;

    internal static Result<ArticlePlan> Clean(ArticlePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var main = Trim(plan.MainKeyword);
        var secondary = plan.SecondaryKeywords
            .Select(k => k.Trim())
            .Where(k => k.Length > 0 && !string.Equals(k, main, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var clean = plan with { MainKeyword = main, SecondaryKeywords = secondary, Reader = Trim(plan.Reader), Notes = Trim(plan.Notes) };
        Error? error =
            main?.Length > MaxKeywordLength || secondary.Any(k => k.Length > MaxKeywordLength) ? CampaignErrors.KeywordTooLong
            : secondary.Count > MaxSecondaryKeywords ? CampaignErrors.TooManyKeywords
            : clean.Reader?.Length > MaxReaderLength ? CampaignErrors.ReaderTooLong
            : clean.Notes?.Length > MaxNotesLength ? CampaignErrors.NotesTooLong
            : plan.WordCount is < MinWords or > MaxWords ? CampaignErrors.WordCountOutOfRange
            : null;
        return error is null ? Result.Success(clean) : Result.Failure<ArticlePlan>(error);
    }

    private static string? Trim(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
