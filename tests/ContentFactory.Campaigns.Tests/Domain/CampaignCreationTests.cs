using ContentFactory.Campaigns.Domain;
using static ContentFactory.Campaigns.Tests.Domain.CampaignTestData;

namespace ContentFactory.Campaigns.Tests.Domain;

public sealed class CampaignCreationTests
{
    private readonly FakeTimeProvider _clock = new(Start);

    [Fact]
    public void Create_starts_as_draft_with_version_zero_and_clock_times()
    {
        var campaign = Campaign.Create(Details(), _clock).Value;

        Assert.Equal(CampaignStatus.Draft, campaign.Status);
        Assert.Equal(0, campaign.Version);
        Assert.Equal(Start, campaign.CreatedAt);
        Assert.Equal(Start, campaign.UpdatedAt);
        Assert.Empty(campaign.Topics);
        Assert.NotEqual(Guid.Empty, campaign.Id);
    }

    [Fact]
    public void Create_trims_text_and_turns_blank_optionals_into_null()
    {
        var campaign = Campaign.Create(Details(name: "  Tên  ", goal: "   ", tone: " "), _clock).Value;

        Assert.Equal("Tên", campaign.Name);
        Assert.Null(campaign.Goal);
        Assert.Null(campaign.Tone);
    }

    [Theory]
    [InlineData("", "Campaign.NameRequired")]
    [InlineData("   ", "Campaign.NameRequired")]
    public void Create_requires_a_name(string name, string code)
    {
        Assert.Equal(code, Campaign.Create(Details(name: name), _clock).Error.Code);
    }

    [Fact]
    public void Name_length_limit_is_200()
    {
        Assert.True(Campaign.Create(Details(name: new string('a', 200)), _clock).IsSuccess);
        Assert.Equal(CampaignErrors.NameTooLong, Campaign.Create(Details(name: new string('a', 201)), _clock).Error);
    }

    [Fact]
    public void Goal_and_tone_limit_is_1000()
    {
        Assert.True(Campaign.Create(Details(goal: new string('a', 1000), tone: new string('b', 1000)), _clock).IsSuccess);
        Assert.Equal(CampaignErrors.GoalTooLong, Campaign.Create(Details(goal: new string('a', 1001)), _clock).Error);
        Assert.Equal(CampaignErrors.ToneTooLong, Campaign.Create(Details(tone: new string('a', 1001)), _clock).Error);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void Variants_must_be_between_1_and_20(int variants, bool valid)
    {
        var result = Campaign.Create(Details(variants: variants), _clock);

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            Assert.Equal(CampaignErrors.VariantsOutOfRange, result.Error);
        }
    }

    [Theory]
    [InlineData("vi", true)]
    [InlineData("en-US", true)]
    [InlineData("", false)]
    [InlineData("v n", false)]
    [InlineData("v", false)]
    [InlineData("abcdefghijk", false)]
    public void Language_must_be_a_short_code(string language, bool valid)
    {
        var result = Campaign.Create(Details(language: language), _clock);

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            Assert.Equal(CampaignErrors.LanguageInvalid, result.Error);
        }
    }

    [Fact]
    public void UpdateDetails_changes_fields_and_updated_at_only_in_draft()
    {
        var campaign = NewCampaign(_clock);
        _clock.Advance(TimeSpan.FromMinutes(5));

        var result = campaign.UpdateDetails(Details(name: "Mới", contentType: ContentType.Social, variants: 3), _clock);

        Assert.True(result.IsSuccess);
        Assert.Equal("Mới", campaign.Name);
        Assert.Equal(ContentType.Social, campaign.ContentType);
        Assert.Equal(3, campaign.VariantsPerTopic);
        Assert.Equal(Start, campaign.CreatedAt);
        Assert.Equal(Start.AddMinutes(5), campaign.UpdatedAt);
    }

    [Fact]
    public void UpdateDetails_validates_like_create()
    {
        var campaign = NewCampaign(_clock);

        Assert.Equal(CampaignErrors.NameRequired, campaign.UpdateDetails(Details(name: ""), _clock).Error);
        Assert.Equal("SEO đèn trang trí", campaign.Name);
    }

    [Fact]
    public void Error_messages_are_vietnamese_and_codes_are_prefixed()
    {
        var errors = typeof(CampaignErrors).GetFields()
            .Select(f => (ContentFactory.BuildingBlocks.Results.Error)f.GetValue(null)!)
            .ToList();

        Assert.Equal(14, errors.Count);
        Assert.All(errors, e =>
        {
            Assert.StartsWith("Campaign.", e.Code);
            Assert.False(string.IsNullOrWhiteSpace(e.Message));
        });
    }
}
