namespace ContentFactory.Campaigns.Domain;

public sealed record CampaignDetails(
    string Name,
    string? Goal,
    ContentType ContentType,
    string Language,
    string? Tone,
    int VariantsPerTopic,
    Guid? WritingStyleId = null,
    Guid? BusinessProfileId = null);
