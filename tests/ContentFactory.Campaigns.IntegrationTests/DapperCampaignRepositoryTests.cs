using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Domain;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Campaigns.IntegrationTests;

public sealed class DapperCampaignRepositoryTests(MariaDbFixture fixture) : IClassFixture<MariaDbFixture>
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Article_plans_round_trip_and_changes_keep_the_topic_row()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("Kế hoạch");
        campaign.AddTopics("nhập tay", TimeProvider.System);
        var plan = new ArticlePlan("đèn \"ngủ\" 🌙", ["đèn đẹp", "mẫu đèn"], ArticleIntent.Compare, "người thuê nhà", 1_500, "nhắc bảo hành");
        campaign.AddArticles([("Bài một", plan)], TimeProvider.System);
        await repository.AddAsync(campaign, _ct);

        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Null(loaded.Topics[0].Plan);
        Assert.Equivalent(plan, loaded.Topics[1].Plan, strict: true);

        loaded.UpdateArticle(loaded.Topics[1].Id, "Bài 1", plan with { MainKeyword = "đèn bàn" }, TimeProvider.System);
        Assert.True((await repository.UpdateAsync(loaded, _ct)).IsSuccess);
        var changed = (await repository.GetAsync(campaign.Id, _ct))!.Topics[1];
        Assert.Equal((campaign.Topics[1].Id, "Bài 1", "đèn bàn"), (changed.Id, changed.Text, changed.Plan!.MainKeyword));

        Assert.Empty(await repository.ListUsedKeywordsAsync(campaign.Id, _ct));
        Assert.Equal([new UsedKeyword("đèn bàn", "Kế hoạch")], await repository.ListUsedKeywordsAsync(Guid.NewGuid(), _ct));
    }

    [Fact]
    public async Task Add_then_get_round_trips_all_fields_including_vietnamese_and_emoji()
    {
        var (repository, _) = await ArrangeAsync();
        var styleId = Guid.NewGuid();
        var profileId = Guid.NewGuid();
        var campaign = Campaign.Create(Details("Chiến dịch 🎯 Đèn trang trí") with { WritingStyleId = styleId, BusinessProfileId = profileId }, TimeProvider.System).Value;
        campaign.AddTopics("Đèn ngủ 🌙\nĐèn chùm pha lê", TimeProvider.System);

        await repository.AddAsync(campaign, _ct);
        var loaded = await repository.GetAsync(campaign.Id, _ct);

        Assert.NotNull(loaded);
        Assert.Equal("Chiến dịch 🎯 Đèn trang trí", loaded.Name);
        Assert.Equal("Tăng traffic", loaded.Goal);
        Assert.Equal(ContentType.LongForm, loaded.ContentType);
        Assert.Equal("vi", loaded.Language);
        Assert.Null(loaded.Tone);
        Assert.Equal(3, loaded.VariantsPerTopic);
        Assert.Equal(styleId, loaded.WritingStyleId);
        Assert.Equal(profileId, loaded.BusinessProfileId);
        Assert.Equal(1, await repository.CountByBusinessProfileAsync(profileId, _ct));
        Assert.Equal(0, await repository.CountByBusinessProfileAsync(styleId, _ct));
        Assert.Equal(CampaignStatus.Draft, loaded.Status);
        Assert.Equal(campaign.Topics, loaded.Topics);
        Assert.Equal(campaign.CreatedAt.ToUnixTimeMilliseconds(), loaded.CreatedAt.ToUnixTimeMilliseconds());
        Assert.Equal(TimeSpan.Zero, loaded.CreatedAt.Offset);
        Assert.Equal(0, loaded.Version);
    }

    [Fact]
    public async Task Pinned_and_removed_facts_are_stored_per_article()
    {
        var (repository, _) = await ArrangeAsync();
        var (pinned, removed) = (Guid.NewGuid(), Guid.NewGuid());
        var campaign = NewCampaign("Ghim");
        campaign.AddTopics("một\nhai", TimeProvider.System);
        campaign.SetTopicFacts(campaign.Topics[0].Id, [pinned], [], TimeProvider.System);
        await repository.AddAsync(campaign, _ct);

        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Equal([pinned], loaded.Topics[0].Facts!.Pinned);
        loaded.SetTopicFacts(loaded.Topics[0].Id, [], [], TimeProvider.System);
        loaded.SetTopicFacts(loaded.Topics[1].Id, [], [removed], TimeProvider.System);
        await repository.UpdateAsync(loaded, _ct);

        var reloaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Null(reloaded.Topics[0].Facts);
        Assert.Equal([removed], reloaded.Topics[1].Facts!.Excluded);
    }

    [Fact]
    public async Task Update_with_current_version_saves_and_increments()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("A");
        await repository.AddAsync(campaign, _ct);

        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        loaded.AddTopics("x", TimeProvider.System);
        loaded.MarkReady(TimeProvider.System);
        var saved = await repository.UpdateAsync(loaded, _ct);

        Assert.Equal(1, saved.Value);
        var reloaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Equal(CampaignStatus.Ready, reloaded.Status);
        Assert.Equal(["x"], reloaded.Topics.Select(t => t.Text));
        Assert.Equal(1, reloaded.Version);
    }

    [Fact]
    public async Task Update_with_stale_version_is_a_conflict_and_changes_nothing()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("A");
        await repository.AddAsync(campaign, _ct);
        var first = (await repository.GetAsync(campaign.Id, _ct))!;
        var second = (await repository.GetAsync(campaign.Id, _ct))!;
        first.AddTopics("từ người 1", TimeProvider.System);
        await repository.UpdateAsync(first, _ct);

        second.AddTopics("từ người 2", TimeProvider.System);
        var result = await repository.UpdateAsync(second, _ct);

        Assert.Equal(CampaignErrors.ConcurrencyConflict, result.Error);
        Assert.Equal(1, (await repository.GetAsync(campaign.Id, _ct))!.Version);
        Assert.Equal(["từ người 1"], (await repository.GetAsync(campaign.Id, _ct))!.Topics.Select(t => t.Text));
    }

    [Fact]
    public async Task Saves_five_thousand_topics_in_order()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("Lớn");
        campaign.AddTopics(string.Join('\n', Enumerable.Range(1, 5000).Select(i => $"Chủ đề {i}")), TimeProvider.System);

        await repository.AddAsync(campaign, _ct);
        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;

        Assert.Equal(5000, loaded.Topics.Count);
        Assert.Equal("Chủ đề 1", loaded.Topics[0].Text);
        Assert.Equal("Chủ đề 5000", loaded.Topics[^1].Text);
        Assert.Equal(Enumerable.Range(0, 5000), loaded.Topics.Select(t => t.Position));
    }

    [Fact]
    public async Task Delete_removes_campaign_and_its_topics()
    {
        var (repository, connections) = await ArrangeAsync();
        var campaign = NewCampaign("Xóa");
        campaign.AddTopics("a\nb", TimeProvider.System);
        await repository.AddAsync(campaign, _ct);

        await repository.DeleteAsync(campaign.Id, _ct);

        Assert.Null(await repository.GetAsync(campaign.Id, _ct));
        Assert.Equal(0L, await ScalarAsync(connections, "SELECT COUNT(*) FROM campaign_topics"));
    }

    [Fact]
    public async Task List_returns_topic_counts_newest_first()
    {
        var (repository, _) = await ArrangeAsync();
        var clock = new FixedClock(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var older = Campaign.Create(Details("Cũ"), clock).Value;
        older.AddTopics("a\nb", clock);
        clock.Now = clock.Now.AddHours(1);
        var newer = Campaign.Create(Details("Mới"), clock).Value;
        await repository.AddAsync(older, _ct);
        await repository.AddAsync(newer, _ct);

        var list = await repository.ListAsync(_ct);

        Assert.Equal(["Mới", "Cũ"], list.Select(s => s.Name));
        Assert.Equal([0, 2], list.Select(s => s.TopicCount));
    }

    [Fact]
    public async Task Changes_keep_untouched_topic_rows_so_future_child_rows_survive()
    {
        var (repository, connections) = await ArrangeAsync();
        await ExecuteAsync(connections, "CREATE TABLE IF NOT EXISTS test_topic_progress (topic_id CHAR(36) NOT NULL, FOREIGN KEY (topic_id) REFERENCES campaign_topics (id) ON DELETE CASCADE) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci; DELETE FROM test_topic_progress;");
        var campaign = NewCampaign("Tiến độ");
        campaign.AddTopics("a\nb\nc", TimeProvider.System);
        await repository.AddAsync(campaign, _ct);
        var keptId = campaign.Topics[2].Id;
        await ExecuteAsync(connections, $"INSERT INTO test_topic_progress VALUES ('{keptId}')");

        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        loaded.RemoveTopic(loaded.Topics[0].Id, TimeProvider.System);
        var v1 = await repository.UpdateAsync(loaded, _ct);
        loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        loaded.MarkReady(TimeProvider.System);
        await repository.UpdateAsync(loaded, _ct);

        Assert.True(v1.IsSuccess);
        Assert.Equal(1L, await ScalarAsync(connections, "SELECT COUNT(*) FROM test_topic_progress"));
        var reloaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Equal(["b", "c"], reloaded.Topics.Select(t => t.Text));
        Assert.Equal([0, 1], reloaded.Topics.Select(t => t.Position));
        Assert.Equal(keptId, reloaded.Topics[1].Id);
    }

    [Fact]
    public async Task Removing_and_adding_topics_in_one_save_keeps_order()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("Thứ tự");
        campaign.AddTopics("a\nb\nc", TimeProvider.System);
        await repository.AddAsync(campaign, _ct);

        var loaded = (await repository.GetAsync(campaign.Id, _ct))!;
        loaded.RemoveTopic(loaded.Topics[1].Id, TimeProvider.System);
        loaded.AddTopics("d", TimeProvider.System);
        await repository.UpdateAsync(loaded, _ct);

        var reloaded = (await repository.GetAsync(campaign.Id, _ct))!;
        Assert.Equal(["a", "c", "d"], reloaded.Topics.Select(t => t.Text));
        Assert.Equal([0, 1, 2], reloaded.Topics.Select(t => t.Position));
    }

    [Fact]
    public async Task Delete_refuses_a_campaign_that_is_no_longer_deletable_in_the_database()
    {
        var (repository, _) = await ArrangeAsync();
        var campaign = NewCampaign("Đang chạy ở nơi khác");
        campaign.AddTopics("a", TimeProvider.System);
        await repository.AddAsync(campaign, _ct);
        var other = (await repository.GetAsync(campaign.Id, _ct))!;
        other.MarkReady(TimeProvider.System);
        await repository.UpdateAsync(other, _ct);

        var deleted = await repository.DeleteAsync(campaign.Id, _ct);

        Assert.False(deleted);
        Assert.NotNull(await repository.GetAsync(campaign.Id, _ct));
    }

    [Fact]
    public async Task Migrator_can_run_twice()
    {
        var (_, _) = await ArrangeAsync();

        Assert.True(fixture.Services!.GetRequiredService<IDatabaseMigrator>().Migrate().IsSuccess);
    }

    private static CampaignDetails Details(string name) => new(name, "Tăng traffic", ContentType.LongForm, "vi", null, 3);

    private static Campaign NewCampaign(string name) => Campaign.Create(Details(name), TimeProvider.System).Value;

    private async Task<(ICampaignRepository Repository, IDbConnectionFactory Connections)> ArrangeAsync()
    {
        var services = fixture.Require();
        var connections = services.GetRequiredService<IDbConnectionFactory>();
        await ExecuteAsync(connections, "DELETE FROM campaign_topics; DELETE FROM campaigns;");
        return (services.GetRequiredService<ICampaignRepository>(), connections);
    }

    private async Task ExecuteAsync(IDbConnectionFactory connections, string sql)
    {
        await using var connection = await connections.OpenConnectionAsync(_ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task<long> ScalarAsync(IDbConnectionFactory connections, string sql)
    {
        await using var connection = await connections.OpenConnectionAsync(_ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(_ct));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
