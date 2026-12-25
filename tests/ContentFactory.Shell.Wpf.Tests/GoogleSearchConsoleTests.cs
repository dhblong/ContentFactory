using System.Net.Http;
using System.Text.Json;
using ContentFactory.GoogleServices.Infrastructure;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class GoogleSearchConsoleTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task SearchConsole_query_escapes_site_and_maps_rows()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("""
            {"rows":[{"keys":["đèn ngủ"],"clicks":8,"impressions":120,"ctr":0.06,"position":4.5}]}
            """));
        var console = await CreateAsync(handler);

        var rows = await console.QueryAsync("sc-domain:example.vn", new DateOnly(2026, 11, 21), new DateOnly(2026, 12, 18), _ct);

        var request = Assert.Single(handler.Captured);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            "https://www.googleapis.com/webmasters/v3/sites/sc-domain%3Aexample.vn/searchAnalytics/query",
            request.Uri.AbsoluteUri);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("2026-11-21", body.RootElement.GetProperty("startDate").GetString());
        Assert.Equal("2026-12-18", body.RootElement.GetProperty("endDate").GetString());
        Assert.Equal("query", body.RootElement.GetProperty("dimensions")[0].GetString());
        Assert.Equal(25000, body.RootElement.GetProperty("rowLimit").GetInt32());
        var row = Assert.Single(rows);
        Assert.Equal(("đèn ngủ", 120L, 8L, 4.5), (row.Query, row.Impressions, row.Clicks, row.Position));
    }

    [Fact]
    public async Task SearchConsole_lists_verified_sites_only()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("""
            {"siteEntry":[{"siteUrl":"https://example.vn/","permissionLevel":"siteOwner"},
                          {"siteUrl":"sc-domain:other.vn","permissionLevel":"siteUnverifiedUser"}]}
            """));
        var console = await CreateAsync(handler);

        Assert.Equal(["https://example.vn/"], await console.ListSitesAsync(_ct));
    }

    private static async Task<GoogleSearchConsole> CreateAsync(RecordingHandler handler)
    {
        var store = await GoogleFakes.CreateConnectedStoreAsync(GoogleAuthorizationService.SearchConsoleScope);
        return new GoogleSearchConsole(store, new HandlerClientFactory(handler));
    }
}
