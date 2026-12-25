using System.Text.Json;
using ContentFactory.GoogleServices.Application;
using Google.Apis.Util.Store;

namespace ContentFactory.GoogleServices.Infrastructure;

/// <summary>Keyword Planner (Google Ads API v26) cho toàn Việt Nam, tiếng Việt, mạng Google Search.</summary>
public sealed class GoogleKeywordPlanner(
    IDataStore store,
    IHttpClientFactory clients,
    IGoogleAdsAccountSettings accounts,
    GoogleAdsThrottle throttle) : IGoogleKeywordPlanner
{
    internal const string AdsApiBase = "https://googleads.googleapis.com/v26";
    private const string GeoVietnam = "geoTargetConstants/2704";
    private const string LanguageVietnamese = "languageConstants/1040";
    private const string Network = "GOOGLE_SEARCH";
    private const string ServiceName = "Google Ads";

    private readonly GoogleApiClient _api = new(store, clients);

    public async Task<IReadOnlyList<GoogleHistoricalResult>> GetHistoricalMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        var body = new Dictionary<string, object>
        {
            ["keywords"] = keywords,
            ["language"] = LanguageVietnamese,
            ["geoTargetConstants"] = new[] { GeoVietnam },
            ["keywordPlanNetwork"] = Network,
        };
        using var document = await PostAsync("generateKeywordHistoricalMetrics", body, ct);
        if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return [.. results.EnumerateArray().Select(r => new GoogleHistoricalResult(
            r.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "",
            r.TryGetProperty("closeVariants", out var variants) && variants.ValueKind == JsonValueKind.Array
                ? [.. variants.EnumerateArray().Select(v => v.GetString() ?? "").Where(v => v.Length > 0)]
                : [],
            ReadMetrics(r, "keywordMetrics")))];
    }

    public async Task<GoogleIdeasPage> GetIdeasAsync(GoogleIdeaSeed seed, string? pageToken, int pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var body = new Dictionary<string, object>
        {
            ["language"] = LanguageVietnamese,
            ["geoTargetConstants"] = new[] { GeoVietnam },
            ["keywordPlanNetwork"] = Network,
            ["includeAdultKeywords"] = false,
            ["pageSize"] = pageSize,
        };
        switch (seed.Kind)
        {
            case "keywords":
                body["keywordSeed"] = new { keywords = seed.Keywords };
                break;
            case "url":
                body["urlSeed"] = new { url = seed.Url };
                break;
            case "site":
                body["siteSeed"] = new { site = seed.Site };
                break;
            default:
                throw new ArgumentException($"Loại gợi ý không hợp lệ: {seed.Kind}", nameof(seed));
        }

        if (!string.IsNullOrEmpty(pageToken))
        {
            body["pageToken"] = pageToken;
        }

        using var document = await PostAsync("generateKeywordIdeas", body, ct);
        var ideas = document.RootElement.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array
            ? results.EnumerateArray()
                .Select(r => (Text: r.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "", Metrics: ReadMetrics(r, "keywordIdeaMetrics")))
                .Where(i => i.Text.Length > 0)
                .ToList()
            : [];
        var next = document.RootElement.TryGetProperty("nextPageToken", out var token) ? token.GetString() : null;
        return new GoogleIdeasPage(ideas, string.IsNullOrEmpty(next) ? null : next);
    }

    private async Task<JsonDocument> PostAsync(string method, object body, CancellationToken ct)
    {
        var account = await accounts.GetAsync(ct)
            ?? throw new GoogleApiException("Chưa chọn tài khoản Google Ads. Vào Cài đặt → Google để chọn.");
        var accessToken = await _api.GetAccessTokenAsync(ct);
        var url = $"{AdsApiBase}/customers/{account.CustomerId}:{method}";
        using var response = await throttle.SendAsync(async () =>
        {
            using var request = _api.CreateRequest(HttpMethod.Post, url, accessToken, body);
            if (account.LoginCustomerId is { } login)
            {
                request.Headers.Add("login-customer-id", login);
            }

            return await _api.SendAsync(request, ct);
        }, ct);
        return await GoogleApiClient.ReadJsonAsync(response, ServiceName, ct);
    }

    private static GoogleKeywordMetrics ReadMetrics(JsonElement result, string property)
    {
        if (!result.TryGetProperty(property, out var metrics) || metrics.ValueKind != JsonValueKind.Object)
        {
            return new GoogleKeywordMetrics(null, null, null, null, null);
        }

        var index = GoogleApiClient.ReadInt64(metrics, "competitionIndex");
        return new GoogleKeywordMetrics(
            GoogleApiClient.ReadInt64(metrics, "avgMonthlySearches"),
            metrics.TryGetProperty("competition", out var competition) ? competition.GetString() : null,
            index is null ? null : (int)index.Value,
            GoogleApiClient.ReadInt64(metrics, "lowTopOfPageBidMicros"),
            GoogleApiClient.ReadInt64(metrics, "highTopOfPageBidMicros"));
    }
}
