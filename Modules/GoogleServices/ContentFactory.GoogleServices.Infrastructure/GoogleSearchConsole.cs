using System.Globalization;
using System.Text.Json;
using ContentFactory.GoogleServices.Application;
using Google.Apis.Util.Store;

namespace ContentFactory.GoogleServices.Infrastructure;

public sealed class GoogleSearchConsole(IDataStore store, IHttpClientFactory clients) : IGoogleSearchConsole
{
    private const string ApiBase = "https://www.googleapis.com/webmasters/v3";
    private const string ServiceName = "Search Console";
    private const int RowLimit = 25000;

    private readonly GoogleApiClient _api = new(store, clients);

    public async Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct)
    {
        var token = await _api.GetAccessTokenAsync(ct);
        using var request = _api.CreateRequest(HttpMethod.Get, $"{ApiBase}/sites", token);
        using var response = await _api.SendAsync(request, ct);
        using var document = await GoogleApiClient.ReadJsonAsync(response, ServiceName, ct);
        if (!document.RootElement.TryGetProperty("siteEntry", out var sites) || sites.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. sites.EnumerateArray()
            .Where(s => !s.TryGetProperty("permissionLevel", out var level) || level.GetString() != "siteUnverifiedUser")
            .Select(s => s.TryGetProperty("siteUrl", out var url) ? url.GetString() ?? "" : "")
            .Where(url => url.Length > 0)];
    }

    public async Task<IReadOnlyList<GoogleSearchQuery>> QueryAsync(string siteUrl, DateOnly start, DateOnly end, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteUrl);
        var token = await _api.GetAccessTokenAsync(ct);
        var body = new
        {
            startDate = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            endDate = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dimensions = new[] { "query" },
            rowLimit = RowLimit,
        };
        using var request = _api.CreateRequest(
            HttpMethod.Post, $"{ApiBase}/sites/{Uri.EscapeDataString(siteUrl)}/searchAnalytics/query", token, body);
        using var response = await _api.SendAsync(request, ct);
        using var document = await GoogleApiClient.ReadJsonAsync(response, ServiceName, ct);
        if (!document.RootElement.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. rows.EnumerateArray()
            .Where(r => r.TryGetProperty("keys", out var keys) && keys.ValueKind == JsonValueKind.Array && keys.GetArrayLength() > 0)
            .Select(r => new GoogleSearchQuery(
                r.GetProperty("keys")[0].GetString() ?? "",
                (long)ReadDouble(r, "impressions"),
                (long)ReadDouble(r, "clicks"),
                ReadDouble(r, "position")))];
    }

    private static double ReadDouble(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
}
