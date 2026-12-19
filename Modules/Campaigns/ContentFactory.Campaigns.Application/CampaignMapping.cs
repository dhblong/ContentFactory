using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Application;

public static class CampaignMapping
{
    public static CampaignContentType ToContract(this ContentType value) => Enum.Parse<CampaignContentType>(value.ToString());

    public static ContentType ToDomain(this CampaignContentType value) => Enum.Parse<ContentType>(value.ToString());

    public static CampaignState ToContract(this CampaignStatus value) => Enum.Parse<CampaignState>(value.ToString());

    public static CampaignDetails ToDomain(this CampaignDetailsInput input) =>
        new(input.Name, input.Goal, input.ContentType.ToDomain(), input.Language, input.Tone, input.VariantsPerTopic);

    public static CampaignDto ToDto(this Campaign campaign, int version) => new(
        campaign.Id,
        campaign.Name,
        campaign.Goal,
        campaign.ContentType.ToContract(),
        campaign.Language,
        campaign.Tone,
        campaign.VariantsPerTopic,
        campaign.Status.ToContract(),
        [.. campaign.Topics.Select(t => new TopicDto(t.Id, t.Text, t.Position))],
        campaign.CreatedAt,
        campaign.UpdatedAt,
        version,
        campaign.CanDelete);

    public static CampaignSummaryDto ToSummary(this Campaign campaign) => new(
        campaign.Id,
        campaign.Name,
        campaign.ContentType.ToContract(),
        campaign.Status.ToContract(),
        campaign.Topics.Count,
        campaign.VariantsPerTopic,
        campaign.UpdatedAt);
}
