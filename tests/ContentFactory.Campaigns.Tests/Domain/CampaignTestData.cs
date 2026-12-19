using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Tests.Domain;

internal static class CampaignTestData
{
    public static readonly DateTimeOffset Start = new(2026, 12, 19, 8, 0, 0, TimeSpan.Zero);

    public static CampaignDetails Details(
        string name = "SEO đèn trang trí",
        string? goal = "Tăng traffic danh mục đèn",
        ContentType contentType = ContentType.Seo,
        string language = "vi",
        string? tone = "Thân thiện",
        int variants = 1) => new(name, goal, contentType, language, tone, variants);

    public static Campaign NewCampaign(FakeTimeProvider clock, CampaignDetails? details = null) =>
        Campaign.Create(details ?? Details(), clock).Value;

    public static Campaign InStatus(CampaignStatus status, FakeTimeProvider clock)
    {
        var campaign = NewCampaign(clock);
        campaign.AddTopics("chủ đề 1", clock);
        switch (status)
        {
            case CampaignStatus.Draft:
                break;
            case CampaignStatus.Ready:
                campaign.MarkReady(clock);
                break;
            case CampaignStatus.Running:
                campaign.MarkReady(clock); campaign.Start(clock);
                break;
            case CampaignStatus.Paused:
                campaign.MarkReady(clock); campaign.Start(clock); campaign.Pause(clock);
                break;
            case CampaignStatus.Completed:
                campaign.MarkReady(clock); campaign.Start(clock); campaign.Complete(clock);
                break;
            case CampaignStatus.Cancelled:
                campaign.Cancel(clock);
                break;
        }

        Assert.Equal(status, campaign.Status);
        return campaign;
    }
}
