namespace ContentFactory.Campaigns.Domain;

public sealed record CampaignTopic(Guid Id, string Text, int Position, ArticlePlan? Plan = null, TopicFacts? Facts = null);

/// <summary>Mục hồ sơ thông tin mà người dùng ghim thêm hoặc bỏ cho riêng bài này; null là để app tự chọn.</summary>
public sealed record TopicFacts(IReadOnlyList<Guid> Pinned, IReadOnlyList<Guid> Excluded);

public sealed record TopicImport(int Added, int SkippedDuplicates, int SkippedBlank);
