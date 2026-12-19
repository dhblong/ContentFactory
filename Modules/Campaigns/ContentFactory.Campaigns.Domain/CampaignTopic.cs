namespace ContentFactory.Campaigns.Domain;

public sealed record CampaignTopic(Guid Id, string Text, int Position);

public sealed record TopicImport(int Added, int SkippedDuplicates, int SkippedBlank);
