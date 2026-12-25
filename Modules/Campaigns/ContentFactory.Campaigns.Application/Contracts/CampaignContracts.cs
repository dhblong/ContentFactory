namespace ContentFactory.Campaigns.Application.Contracts;

public enum CampaignContentType
{
    Social,
    Seo,
    LongForm,
}

public enum CampaignState
{
    Draft,
    Ready,
    Running,
    Paused,
    Completed,
    Cancelled,
}

public enum CampaignAction
{
    MarkReady,
    BackToDraft,
    Start,
    Pause,
    Resume,
    Complete,
    Cancel,
}

public sealed record CampaignDetailsInput(
    string Name,
    string? Goal,
    CampaignContentType ContentType,
    string Language,
    string? Tone,
    int VariantsPerTopic,
    Guid? WritingStyleId = null,
    Guid? BusinessProfileId = null);

public enum CampaignArticleIntent
{
    Learn,
    Ideas,
    Compare,
    Buy,
}

public sealed record ArticlePlanDto(
    string? MainKeyword,
    IReadOnlyList<string> SecondaryKeywords,
    CampaignArticleIntent Intent,
    string? Reader,
    int WordCount,
    string? Notes);

/// <param name="TopicId">Bài đã có cần sửa; null là bài mới.</param>
public sealed record ArticleInput(string Title, ArticlePlanDto Plan, Guid? TopicId = null);

/// <summary>Từ khóa đang là từ khóa chính của một bài ở chiến dịch khác.</summary>
public sealed record UsedKeyword(string Keyword, string CampaignName);

public sealed record TopicDto(Guid Id, string Text, int Position, ArticlePlanDto? Plan = null, TopicFactsDto? Facts = null);

/// <summary>Mục hồ sơ thông tin được ghim thêm hoặc bỏ cho riêng một bài.</summary>
public sealed record TopicFactsDto(IReadOnlyList<Guid> Pinned, IReadOnlyList<Guid> Excluded);

public sealed record CampaignDto(
    Guid Id,
    string Name,
    string? Goal,
    CampaignContentType ContentType,
    string Language,
    string? Tone,
    int VariantsPerTopic,
    CampaignState State,
    IReadOnlyList<TopicDto> Topics,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version,
    bool CanDelete,
    Guid? WritingStyleId = null,
    Guid? BusinessProfileId = null);

public sealed record CampaignSummaryDto(
    Guid Id,
    string Name,
    CampaignContentType ContentType,
    CampaignState State,
    int TopicCount,
    int VariantsPerTopic,
    DateTimeOffset UpdatedAt);

public sealed record TopicImportResult(CampaignDto Campaign, int Added, int SkippedDuplicates, int SkippedBlank);

/// <summary>Error codes the UI reacts to.</summary>
public static class CampaignErrorCodes
{
    public const string ConcurrencyConflict = "Campaign.ConcurrencyConflict";
}
