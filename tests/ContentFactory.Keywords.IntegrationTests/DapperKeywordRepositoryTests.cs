using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Keywords.IntegrationTests;

public sealed class DapperKeywordRepositoryTests(MariaDbFixture fixture) : IClassFixture<MariaDbFixture>
{
    private static readonly DateTime Now = new(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Add_ignores_duplicate_keys_and_returns_inserted_ids()
    {
        var repository = await ArrangeAsync();
        var first = await repository.AddAsync([Kw("đèn ngủ"), Kw("đèn bàn")], null, Now, _ct);

        var second = await repository.AddAsync([Kw("Đèn Ngủ"), Kw("đèn chùm")], null, Now, _ct);

        Assert.Equal(2, first.Count);
        Assert.Single(second);
        Assert.Equal(3, (await repository.ListAsync(_ct)).Count);
        var existing = await repository.ExistingKeysAsync([KeywordText.Key("đèn ngủ"), KeywordText.Key("không có")], _ct);
        Assert.Equal([KeywordText.Key("đèn ngủ")], existing);
    }

    [Fact]
    public async Task Delete_cascades_lsi_and_memberships()
    {
        var repository = await ArrangeAsync();
        var ids = await repository.AddAsync([Kw("đèn ngủ")], "Đèn", Now, _ct);
        await repository.AddLsiAsync(ids[0], [Lsi("gỗ óc chó"), Lsi("ánh sáng vàng")], Now, _ct);

        var removedLsi = await repository.DeleteAsync(ids, _ct);

        Assert.Equal(2, removedLsi);
        Assert.Empty(await repository.ListAsync(_ct));
        Assert.Empty(await repository.ListLsiForAsync(ids, _ct));
        Assert.Single(await repository.ListGroupsAsync(_ct));
    }

    [Fact]
    public async Task Add_creates_the_group_only_when_a_keyword_is_added()
    {
        var repository = await ArrangeAsync();
        await repository.AddAsync([Kw("đèn ngủ")], null, Now, _ct);

        var none = await repository.AddAsync([Kw("Đèn Ngủ")], "Nhóm mới", Now, _ct);
        Assert.Empty(none);
        Assert.Empty(await repository.ListGroupsAsync(_ct));

        var ids = await repository.AddAsync([Kw("đèn bàn")], "Nhóm mới", Now, _ct);
        var group = Assert.Single(await repository.ListGroupsAsync(_ct));
        Assert.Equal([group.Id], (await repository.ListAsync(_ct)).Single(k => k.Id == ids[0]).GroupIds);
    }

    [Fact]
    public async Task DeleteGroup_keeps_keywords()
    {
        var repository = await ArrangeAsync();
        await repository.AddAsync([Kw("đèn ngủ")], "Đèn", Now, _ct);
        var group = Assert.Single(await repository.ListGroupsAsync(_ct)).Id;

        await repository.DeleteGroupAsync(group, _ct);

        var keyword = Assert.Single(await repository.ListAsync(_ct));
        Assert.Empty(keyword.GroupIds);
        Assert.Empty(await repository.ListGroupsAsync(_ct));
    }

    [Fact]
    public async Task List_returns_metrics_lsi_count_and_group_ids()
    {
        var repository = await ArrangeAsync();
        var a = await repository.GetOrCreateGroupAsync("A", _ct);
        var b = await repository.GetOrCreateGroupAsync("B", _ct);
        Assert.Equal(a, await repository.GetOrCreateGroupAsync("A", _ct));
        var ids = await repository.AddAsync(
            [new NewKeyword("đèn ngủ", new KeywordMetrics(2900, Competition.Medium, 40, 1_000_000, 5_000_000), KeywordSource.GoogleAds)], "A", Now, _ct);
        await repository.AssignAsync(ids, b, _ct);
        await repository.AddLsiAsync(ids[0], [Lsi("gỗ óc chó")], Now, _ct);

        var keyword = Assert.Single(await repository.ListAsync(_ct));

        Assert.Equal("đèn ngủ", keyword.Text);
        Assert.Equal(new KeywordMetrics(2900, Competition.Medium, 40, 1_000_000, 5_000_000), keyword.Metrics);
        Assert.Equal(KeywordSource.GoogleAds, keyword.Source);
        Assert.Equal(1, keyword.LsiCount);
        Assert.Equal([a, b], keyword.GroupIds.Order());
        Assert.Equal(DateTimeKind.Utc, keyword.MetricsUpdatedAt!.Value.Kind);

        await repository.UnassignAsync(ids, b, _ct);
        Assert.Equal([a], (await repository.ListAsync(_ct))[0].GroupIds);
    }

    [Fact]
    public async Task UpdateMetrics_sets_values_and_timestamp()
    {
        var repository = await ArrangeAsync();
        var ids = await repository.AddAsync([Kw("đèn ngủ")], null, Now, _ct);
        Assert.Null((await repository.ListAsync(_ct))[0].MetricsUpdatedAt);

        await repository.UpdateMetricsAsync([(ids[0], new KeywordMetrics(10, Competition.High, 90, null, null))], Now, _ct);

        var keyword = (await repository.ListAsync(_ct))[0];
        Assert.Equal(10, keyword.Metrics.AvgMonthlySearches);
        Assert.Equal(Competition.High, keyword.Metrics.Competition);
        Assert.Equal(Now, keyword.MetricsUpdatedAt);
    }

    [Fact]
    public async Task LsiByKeywordKey_groups_by_text_key()
    {
        var repository = await ArrangeAsync();
        var ids = await repository.AddAsync([Kw("Đèn Ngủ")], null, Now, _ct);
        await repository.AddLsiAsync(ids[0], [Lsi("gỗ óc chó"), Lsi("Gỗ Óc Chó"), Lsi("ánh sáng vàng")], Now, _ct);
        var lsi = await repository.ListLsiAsync(ids[0], _ct);
        await repository.UpdateLsiMetricsAsync([(lsi[0].Id, 70)], _ct);

        var map = await repository.LsiByKeywordKeyAsync(_ct);

        Assert.Equal(["gỗ óc chó", "ánh sáng vàng"], map[KeywordText.Key("đèn ngủ")]);
        Assert.Equal(70, (await repository.ListLsiAsync(ids[0], _ct)).Single(l => l.Id == lsi[0].Id).AvgMonthlySearches);
        await repository.DeleteLsiAsync(lsi[0].Id, _ct);
        Assert.Single(await repository.ListLsiAsync(ids[0], _ct));
    }

    private static NewKeyword Kw(string text) => new(text, KeywordMetrics.Empty, KeywordSource.Manual);

    private static NewLsi Lsi(string text) => new(text, null, LsiSource.Ai);

    private async Task<IKeywordRepository> ArrangeAsync()
    {
        var services = fixture.Require();
        var connections = services.GetRequiredService<IDbConnectionFactory>();
        await using var connection = await connections.OpenConnectionAsync(_ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM keyword_lsi; DELETE FROM keyword_group_members; DELETE FROM keyword_groups; DELETE FROM keywords;";
        await command.ExecuteNonQueryAsync(_ct);
        return services.GetRequiredService<IKeywordRepository>();
    }
}
