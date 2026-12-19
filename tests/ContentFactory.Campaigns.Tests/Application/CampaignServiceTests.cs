using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Tests.Application;

public sealed class CampaignServiceTests
{
    private static readonly CampaignDetailsInput Input = new("SEO đèn", "Tăng traffic", CampaignContentType.Seo, "vi", "Thân thiện", 2);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero));
    private readonly InMemoryCampaignRepository _repository = new();
    private readonly CampaignService _service;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public CampaignServiceTests()
    {
        _service = new CampaignService(_repository, _clock);
    }

    [Fact]
    public async Task Create_then_get_returns_same_data()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;

        var loaded = (await _service.GetAsync(created.Id, _ct)).Value;

        Assert.Equal(created with { Topics = [] }, loaded with { Topics = [] });
        Assert.Equal("SEO đèn", loaded.Name);
        Assert.Equal(CampaignContentType.Seo, loaded.ContentType);
        Assert.Equal(CampaignState.Draft, loaded.State);
        Assert.Equal(0, loaded.Version);
        Assert.True(loaded.CanDelete);
    }

    [Fact]
    public async Task Create_invalid_returns_error_and_stores_nothing()
    {
        var result = await _service.CreateAsync(Input with { Name = " " }, _ct);

        Assert.Equal(CampaignErrors.NameRequired, result.Error);
        Assert.Equal(0, _repository.Count);
    }

    [Fact]
    public async Task Update_with_stale_version_is_a_conflict_and_changes_nothing()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;
        await _service.UpdateDetailsAsync(created.Id, 0, Input with { Name = "Lần 1" }, _ct);

        var stale = await _service.UpdateDetailsAsync(created.Id, 0, Input with { Name = "Lần 2" }, _ct);

        Assert.Equal(CampaignErrors.ConcurrencyConflict, stale.Error);
        Assert.Equal("Lần 1", (await _service.GetAsync(created.Id, _ct)).Value.Name);
    }

    [Fact]
    public async Task Update_with_current_version_increments_version()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;

        var updated = (await _service.UpdateDetailsAsync(created.Id, 0, Input with { VariantsPerTopic = 5 }, _ct)).Value;

        Assert.Equal(1, updated.Version);
        Assert.Equal(5, updated.VariantsPerTopic);
        Assert.Equal(1, (await _service.GetAsync(created.Id, _ct)).Value.Version);
    }

    [Fact]
    public async Task AddTopics_reports_counts_and_returns_topics()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;

        var import = (await _service.AddTopicsAsync(created.Id, 0, "a\na\n\nb", _ct)).Value;

        Assert.Equal((2, 1, 1), (import.Added, import.SkippedDuplicates, import.SkippedBlank));
        Assert.Equal(["a", "b"], import.Campaign.Topics.Select(t => t.Text));
        Assert.Equal(1, import.Campaign.Version);
    }

    [Fact]
    public async Task RemoveTopic_and_ClearTopics_work_through_service()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;
        var withTopics = (await _service.AddTopicsAsync(created.Id, 0, "a\nb", _ct)).Value.Campaign;

        var removed = (await _service.RemoveTopicAsync(created.Id, 1, withTopics.Topics[0].Id, _ct)).Value;
        Assert.Equal(["b"], removed.Topics.Select(t => t.Text));

        var cleared = (await _service.ClearTopicsAsync(created.Id, 2, _ct)).Value;
        Assert.Empty(cleared.Topics);
    }

    [Fact]
    public async Task ChangeState_applies_domain_rules()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;
        await _service.AddTopicsAsync(created.Id, 0, "a", _ct);

        var ready = (await _service.ChangeStateAsync(created.Id, 1, CampaignAction.MarkReady, _ct)).Value;
        Assert.Equal(CampaignState.Ready, ready.State);
        Assert.False(ready.CanDelete);

        var invalid = await _service.ChangeStateAsync(created.Id, 2, CampaignAction.Pause, _ct);
        Assert.Equal(CampaignErrors.InvalidTransition, invalid.Error);
    }

    [Fact]
    public async Task Delete_respects_status_rule()
    {
        var created = (await _service.CreateAsync(Input, _ct)).Value;
        await _service.AddTopicsAsync(created.Id, 0, "a", _ct);
        await _service.ChangeStateAsync(created.Id, 1, CampaignAction.MarkReady, _ct);

        Assert.Equal(CampaignErrors.CannotDelete, (await _service.DeleteAsync(created.Id, _ct)).Error);

        await _service.ChangeStateAsync(created.Id, 2, CampaignAction.Cancel, _ct);
        Assert.True((await _service.DeleteAsync(created.Id, _ct)).IsSuccess);
        Assert.Empty(await _service.ListAsync(_ct));
    }

    [Fact]
    public async Task Unknown_id_is_not_found_everywhere()
    {
        var id = Guid.NewGuid();

        Assert.Equal(CampaignErrors.NotFound, (await _service.GetAsync(id, _ct)).Error);
        Assert.Equal(CampaignErrors.NotFound, (await _service.UpdateDetailsAsync(id, 0, Input, _ct)).Error);
        Assert.Equal(CampaignErrors.NotFound, (await _service.AddTopicsAsync(id, 0, "a", _ct)).Error);
        Assert.Equal(CampaignErrors.NotFound, (await _service.ChangeStateAsync(id, 0, CampaignAction.Cancel, _ct)).Error);
        Assert.Equal(CampaignErrors.NotFound, (await _service.DeleteAsync(id, _ct)).Error);
    }

    [Fact]
    public async Task List_returns_summaries_newest_first()
    {
        var first = (await _service.CreateAsync(Input with { Name = "A" }, _ct)).Value;
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _service.CreateAsync(Input with { Name = "B" }, _ct);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _service.AddTopicsAsync(first.Id, 0, "x\ny", _ct);

        var list = await _service.ListAsync(_ct);

        Assert.Equal(["A", "B"], list.Select(s => s.Name));
        Assert.Equal(2, list[0].TopicCount);
    }

    [Fact]
    public void Conflict_error_code_is_published_in_contracts()
    {
        Assert.Equal(CampaignErrorCodes.ConcurrencyConflict, CampaignErrors.ConcurrencyConflict.Code);
    }

    [Fact]
    public void Contract_enums_mirror_domain_enums()
    {
        Assert.Equal(Enum.GetNames<ContentType>(), Enum.GetNames<CampaignContentType>());
        Assert.Equal(Enum.GetNames<CampaignStatus>(), Enum.GetNames<CampaignState>());
        foreach (var value in Enum.GetValues<CampaignContentType>())
        {
            Assert.Equal(value, value.ToDomain().ToContract());
        }

        foreach (var value in Enum.GetValues<CampaignStatus>())
        {
            Assert.Equal(value.ToString(), value.ToContract().ToString());
        }
    }
}
