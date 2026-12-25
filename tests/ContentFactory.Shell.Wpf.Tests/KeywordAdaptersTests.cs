using ContentFactory.Ai;
using ContentFactory.GoogleServices.Application;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.Services.Keywords;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class KeywordAdaptersTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Metrics_adapter_maps_competition_and_close_variants()
    {
        var planner = new FakePlanner
        {
            Historical =
            [
                new("đèn ngủ", ["Den Ngu", "đèn ngủ gỗ"], new GoogleKeywordMetrics(2900, "MEDIUM", 40, 1_000_000, 5_000_000)),
                new("đèn ngủ gỗ", [], new GoogleKeywordMetrics(880, "UNSPECIFIED", null, null, null)),
            ],
        };
        var source = new GoogleKeywordMetricsSource(planner);

        var lookup = await source.GetMetricsAsync(["đèn ngủ", "den ngu", "đèn ngủ gỗ"], _ct);

        Assert.Equal(new KeywordMetrics(2900, Competition.Medium, 40, 1_000_000, 5_000_000), lookup.ByKey["đèn ngủ"]);
        Assert.Equal(new KeywordMetrics(880, null, null, null, null), lookup.ByKey["đèn ngủ gỗ"]);
        Assert.Equal("đèn ngủ", lookup.MergedInto["den ngu"]);
        Assert.False(lookup.MergedInto.ContainsKey("đèn ngủ gỗ"));
        Assert.Equal(["đèn ngủ", "den ngu", "đèn ngủ gỗ"], planner.HistoricalRequests.Single());
    }

    [Fact]
    public async Task Metrics_adapter_requests_ideas_with_page_size_1000()
    {
        var planner = new FakePlanner { IdeasPage = new([("đèn bàn", new GoogleKeywordMetrics(500, "LOW", 10, null, null))], "next") };
        var source = new GoogleKeywordMetricsSource(planner);

        var page = await source.GetIdeasAsync(new KeywordIdeaSeed(KeywordSeedKind.Site, [], null, "a.com"), "p1", _ct);

        var (seed, token, size) = planner.IdeasRequests.Single();
        Assert.Equal(("site", "a.com", "p1", 1000), (seed.Kind, seed.Site, token, size));
        Assert.Equal(new KeywordIdea("đèn bàn", new KeywordMetrics(500, Competition.Low, 10, null, null)), Assert.Single(page.Ideas));
        Assert.Equal("next", page.NextPageToken);
    }

    [Fact]
    public async Task Metrics_adapter_wraps_google_errors()
    {
        var source = new GoogleKeywordMetricsSource(new FakePlanner { Error = new GoogleApiException("Chưa chọn tài khoản Google Ads.") });

        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => source.GetMetricsAsync(["đèn"], _ct));

        Assert.Equal("Chưa chọn tài khoản Google Ads.", error.Message);
        await Assert.ThrowsAsync<KeywordSourceException>(
            () => source.GetIdeasAsync(new KeywordIdeaSeed(KeywordSeedKind.Keywords, ["đèn"], null, null), null, _ct));
    }

    [Theory]
    [InlineData(SearchPeriod.Days28, "2026-11-21")]
    [InlineData(SearchPeriod.Months3, "2026-09-20")]
    [InlineData(SearchPeriod.Months12, "2025-12-19")]
    public async Task Search_adapter_uses_period_ending_two_days_ago(SearchPeriod period, string start)
    {
        var console = new FakeSearchConsole { Rows = [new("đèn ngủ", 120, 8, 4.5)] };
        var time = new ManualTime { Now = new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.FromHours(7)) };
        var source = new GoogleSearchQuerySource(console, time);

        var rows = await source.GetQueriesAsync("sc-domain:a.com", period, _ct);

        Assert.Equal(("sc-domain:a.com", DateOnly.Parse(start), new DateOnly(2026, 12, 18)), console.Requests.Single());
        Assert.Equal(new SearchQueryRow("đèn ngủ", 120, 8, 4.5), Assert.Single(rows));
    }

    [Fact]
    public async Task Search_adapter_lists_sites_and_wraps_errors()
    {
        var console = new FakeSearchConsole { Sites = ["https://a.com/"] };
        Assert.Equal(["https://a.com/"], await new GoogleSearchQuerySource(console, TimeProvider.System).ListSitesAsync(_ct));

        console.Error = new GoogleApiException("Chưa đăng nhập Google.");
        var error = await Assert.ThrowsAsync<KeywordSourceException>(() => new GoogleSearchQuerySource(console, TimeProvider.System).ListSitesAsync(_ct));
        Assert.Equal("Chưa đăng nhập Google.", error.Message);
    }

    [Fact]
    public void Ai_catalog_lists_enabled_providers_default_first()
    {
        var settings = new FakeAiSettingsService
        {
            Stored =
            [
                new("OpenAI", AiProviderKind.OpenAI, "sk", "gpt-5", "", Enabled: true, IsDefault: false),
                new("Tắt", AiProviderKind.Gemini, "g", "gemini", "", Enabled: false, IsDefault: false),
                new("Không key", AiProviderKind.Claude, "", "claude-opus-5-5", "", Enabled: true, IsDefault: false),
                new("Không model", AiProviderKind.DeepSeek, "ds", "", "", Enabled: true, IsDefault: false),
                new("LM Studio", AiProviderKind.OpenAICompatible, "", "qwen3", "http://localhost:1234/v1", Enabled: true, IsDefault: false),
                new("Claude", AiProviderKind.Claude, "ck", "claude-opus-5-5", "", Enabled: true, IsDefault: true),
            ],
        };

        var models = new AiSettingsModelCatalog(settings).ListEnabled();

        Assert.Equal(["Claude", "OpenAI", "LM Studio"], models.Select(m => m.Name));
        Assert.Equal(new AiModelChoice("Claude", AiKind.Claude, "ck", "claude-opus-5-5", "", true), models[0]);
        Assert.Equal(AiKind.OpenAICompatible, models[2].Kind);
        Assert.Equal("http://localhost:1234/v1", models[2].BaseUrl);
    }

    private sealed class FakePlanner : IGoogleKeywordPlanner
    {
        public List<GoogleHistoricalResult> Historical { get; init; } = [];

        public GoogleIdeasPage IdeasPage { get; init; } = new([], null);

        public Exception? Error { get; init; }

        public List<IReadOnlyList<string>> HistoricalRequests { get; } = [];

        public List<(GoogleIdeaSeed Seed, string? Token, int Size)> IdeasRequests { get; } = [];

        public Task<IReadOnlyList<GoogleHistoricalResult>> GetHistoricalMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct)
        {
            HistoricalRequests.Add(keywords);
            return Error is null ? Task.FromResult<IReadOnlyList<GoogleHistoricalResult>>(Historical) : Task.FromException<IReadOnlyList<GoogleHistoricalResult>>(Error);
        }

        public Task<GoogleIdeasPage> GetIdeasAsync(GoogleIdeaSeed seed, string? pageToken, int pageSize, CancellationToken ct)
        {
            IdeasRequests.Add((seed, pageToken, pageSize));
            return Error is null ? Task.FromResult(IdeasPage) : Task.FromException<GoogleIdeasPage>(Error);
        }
    }

    private sealed class FakeSearchConsole : IGoogleSearchConsole
    {
        public List<string> Sites { get; init; } = [];

        public List<GoogleSearchQuery> Rows { get; init; } = [];

        public Exception? Error { get; set; }

        public List<(string Site, DateOnly Start, DateOnly End)> Requests { get; } = [];

        public Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct) =>
            Error is null ? Task.FromResult<IReadOnlyList<string>>(Sites) : Task.FromException<IReadOnlyList<string>>(Error);

        public Task<IReadOnlyList<GoogleSearchQuery>> QueryAsync(string siteUrl, DateOnly start, DateOnly end, CancellationToken ct)
        {
            Requests.Add((siteUrl, start, end));
            return Error is null ? Task.FromResult<IReadOnlyList<GoogleSearchQuery>>(Rows) : Task.FromException<IReadOnlyList<GoogleSearchQuery>>(Error);
        }
    }
}
