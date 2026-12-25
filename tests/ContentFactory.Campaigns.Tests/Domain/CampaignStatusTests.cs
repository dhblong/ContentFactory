using ContentFactory.Campaigns.Domain;
using static ContentFactory.Campaigns.Tests.Domain.CampaignTestData;

namespace ContentFactory.Campaigns.Tests.Domain;

public sealed class CampaignStatusTests
{
    private readonly FakeTimeProvider _clock = new(Start);

    public enum Action { MarkReady, BackToDraft, Start, Pause, Resume, Complete, Cancel }

    // Allowed transitions from the spec; anything else is InvalidTransition.
    private static readonly Dictionary<(CampaignStatus, Action), CampaignStatus> Allowed = new()
    {
        [(CampaignStatus.Draft, Action.MarkReady)] = CampaignStatus.Ready,
        [(CampaignStatus.Ready, Action.BackToDraft)] = CampaignStatus.Draft,
        [(CampaignStatus.Ready, Action.Start)] = CampaignStatus.Running,
        [(CampaignStatus.Running, Action.Pause)] = CampaignStatus.Paused,
        [(CampaignStatus.Paused, Action.Resume)] = CampaignStatus.Running,
        [(CampaignStatus.Running, Action.Complete)] = CampaignStatus.Completed,
        [(CampaignStatus.Paused, Action.BackToDraft)] = CampaignStatus.Draft,
        [(CampaignStatus.Completed, Action.BackToDraft)] = CampaignStatus.Draft,
        [(CampaignStatus.Draft, Action.Cancel)] = CampaignStatus.Cancelled,
        [(CampaignStatus.Ready, Action.Cancel)] = CampaignStatus.Cancelled,
        [(CampaignStatus.Running, Action.Cancel)] = CampaignStatus.Cancelled,
        [(CampaignStatus.Paused, Action.Cancel)] = CampaignStatus.Cancelled,
    };

    public static TheoryData<CampaignStatus, Action> AllPairs()
    {
        var data = new TheoryData<CampaignStatus, Action>();
        foreach (var status in Enum.GetValues<CampaignStatus>())
        {
            foreach (var action in Enum.GetValues<Action>())
            {
                data.Add(status, action);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Transition_table_matches_spec(CampaignStatus from, Action action)
    {
        var campaign = InStatus(from, _clock);
        _clock.Advance(TimeSpan.FromMinutes(1));

        var result = Apply(campaign, action);

        if (Allowed.TryGetValue((from, action), out var to))
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(to, campaign.Status);
            Assert.Equal(_clock.Now, campaign.UpdatedAt);
        }
        else
        {
            Assert.Equal(CampaignErrors.InvalidTransition, result.Error);
            Assert.Equal(from, campaign.Status);
        }
    }

    [Fact]
    public void MarkReady_requires_at_least_one_topic()
    {
        var campaign = NewCampaign(_clock);

        Assert.Equal(CampaignErrors.NoTopics, campaign.MarkReady(_clock).Error);
        Assert.Equal(CampaignStatus.Draft, campaign.Status);
    }

    [Theory]
    [InlineData(CampaignStatus.Draft, true)]
    [InlineData(CampaignStatus.Ready, false)]
    [InlineData(CampaignStatus.Running, false)]
    [InlineData(CampaignStatus.Paused, false)]
    [InlineData(CampaignStatus.Completed, false)]
    [InlineData(CampaignStatus.Cancelled, true)]
    public void CanDelete_only_in_draft_or_cancelled(CampaignStatus status, bool expected)
    {
        Assert.Equal(expected, InStatus(status, _clock).CanDelete);
    }

    private ContentFactory.BuildingBlocks.Results.Result Apply(Campaign campaign, Action action) => action switch
    {
        Action.MarkReady => campaign.MarkReady(_clock),
        Action.BackToDraft => campaign.BackToDraft(_clock),
        Action.Start => campaign.Start(_clock),
        Action.Pause => campaign.Pause(_clock),
        Action.Resume => campaign.Resume(_clock),
        Action.Complete => campaign.Complete(_clock),
        Action.Cancel => campaign.Cancel(_clock),
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };
}
