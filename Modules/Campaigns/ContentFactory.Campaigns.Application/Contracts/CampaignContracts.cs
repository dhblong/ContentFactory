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
    int VariantsPerTopic);

public sealed record TopicDto(Guid Id, string Text, int Position);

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
    bool CanDelete);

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
