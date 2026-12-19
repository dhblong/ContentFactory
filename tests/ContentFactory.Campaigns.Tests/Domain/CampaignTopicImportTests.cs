using System.Text;
using ContentFactory.Campaigns.Domain;
using static ContentFactory.Campaigns.Tests.Domain.CampaignTestData;

namespace ContentFactory.Campaigns.Tests.Domain;

public sealed class CampaignTopicImportTests
{
    private readonly FakeTimeProvider _clock = new(Start);

    [Fact]
    public void Splits_lines_trims_and_skips_blank_bom_and_crlf()
    {
        var campaign = NewCampaign(_clock);

        var import = campaign.AddTopics("a\r\n\r\n  b  \n\uFEFFc", _clock).Value;

        Assert.Equal(new TopicImport(3, 0, 1), import);
        Assert.Equal(["a", "b", "c"], campaign.Topics.Select(t => t.Text));
        Assert.Equal([0, 1, 2], campaign.Topics.Select(t => t.Position));
        Assert.All(campaign.Topics, t => Assert.NotEqual(Guid.Empty, t.Id));
    }

    [Fact]
    public void Skips_duplicates_ignoring_case_and_unicode_form()
    {
        var campaign = NewCampaign(_clock);
        var text = string.Join('\n', "Việt".Normalize(NormalizationForm.FormC), "VIỆT".Normalize(NormalizationForm.FormD), "việt");

        var import = campaign.AddTopics(text, _clock).Value;

        Assert.Equal(new TopicImport(1, 2, 0), import);
    }

    [Fact]
    public void Skips_topics_already_in_the_campaign()
    {
        var campaign = NewCampaign(_clock);
        campaign.AddTopics("a\nb", _clock);

        var import = campaign.AddTopics("B\nc", _clock).Value;

        Assert.Equal(new TopicImport(1, 1, 0), import);
        Assert.Equal(["a", "b", "c"], campaign.Topics.Select(t => t.Text));
        Assert.Equal([0, 1, 2], campaign.Topics.Select(t => t.Position));
    }

    [Fact]
    public void Rejects_whole_batch_when_a_line_is_longer_than_500()
    {
        var campaign = NewCampaign(_clock);

        var result = campaign.AddTopics("ok\n" + new string('x', 501), _clock);

        Assert.Equal(CampaignErrors.TopicTooLong, result.Error);
        Assert.Empty(campaign.Topics);
    }

    [Fact]
    public void Accepts_line_of_exactly_500()
    {
        var campaign = NewCampaign(_clock);

        Assert.True(campaign.AddTopics(new string('x', 500), _clock).IsSuccess);
    }

    [Fact]
    public void AddTopics_updates_updated_at()
    {
        var campaign = NewCampaign(_clock);
        _clock.Advance(TimeSpan.FromSeconds(30));

        campaign.AddTopics("a", _clock);

        Assert.Equal(Start.AddSeconds(30), campaign.UpdatedAt);
    }

    [Fact]
    public void RemoveTopic_renumbers_positions()
    {
        var campaign = NewCampaign(_clock);
        campaign.AddTopics("a\nb\nc", _clock);

        Assert.True(campaign.RemoveTopic(campaign.Topics[1].Id, _clock).IsSuccess);

        Assert.Equal(["a", "c"], campaign.Topics.Select(t => t.Text));
        Assert.Equal([0, 1], campaign.Topics.Select(t => t.Position));
    }

    [Fact]
    public void RemoveTopic_unknown_id_fails()
    {
        var campaign = NewCampaign(_clock);

        Assert.Equal(CampaignErrors.TopicNotFound, campaign.RemoveTopic(Guid.NewGuid(), _clock).Error);
    }

    [Fact]
    public void ClearTopics_removes_all()
    {
        var campaign = NewCampaign(_clock);
        campaign.AddTopics("a\nb", _clock);

        Assert.True(campaign.ClearTopics(_clock).IsSuccess);
        Assert.Empty(campaign.Topics);
    }

    [Theory]
    [InlineData(CampaignStatus.Ready)]
    [InlineData(CampaignStatus.Running)]
    [InlineData(CampaignStatus.Paused)]
    [InlineData(CampaignStatus.Completed)]
    [InlineData(CampaignStatus.Cancelled)]
    public void Inputs_cannot_change_outside_draft(CampaignStatus status)
    {
        var campaign = InStatus(status, _clock);
        var topicId = campaign.Topics[0].Id;

        Assert.Equal(CampaignErrors.NotEditable, campaign.AddTopics("mới", _clock).Error);
        Assert.Equal(CampaignErrors.NotEditable, campaign.RemoveTopic(topicId, _clock).Error);
        Assert.Equal(CampaignErrors.NotEditable, campaign.ClearTopics(_clock).Error);
        Assert.Equal(CampaignErrors.NotEditable, campaign.UpdateDetails(Details(name: "khác"), _clock).Error);
        Assert.Single(campaign.Topics);
    }
}
