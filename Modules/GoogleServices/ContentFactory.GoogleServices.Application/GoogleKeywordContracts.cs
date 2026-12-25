namespace ContentFactory.GoogleServices.Application;

/// <summary>Số liệu Keyword Planner. Competition là chuỗi Google trả về (LOW/MEDIUM/HIGH).</summary>
public sealed record GoogleKeywordMetrics(
    long? AvgMonthlySearches,
    string? Competition,
    int? CompetitionIndex,
    long? LowBidMicros,
    long? HighBidMicros);

public sealed record GoogleHistoricalResult(string Text, IReadOnlyList<string> CloseVariants, GoogleKeywordMetrics Metrics);

/// <summary>Kind: "keywords", "url" hoặc "site".</summary>
public sealed record GoogleIdeaSeed(string Kind, IReadOnlyList<string> Keywords, string? Url, string? Site);

public sealed record GoogleIdeasPage(IReadOnlyList<(string Text, GoogleKeywordMetrics Metrics)> Ideas, string? NextPageToken);

public sealed record GoogleSearchQuery(string Query, long Impressions, long Clicks, double Position);

public sealed record GoogleAdsAccount(string CustomerId, string? LoginCustomerId);

/// <summary>Lỗi gọi Google; thông điệp đã là tiếng Việt.</summary>
public sealed class GoogleApiException(string message) : Exception(message);

public interface IGoogleKeywordPlanner
{
    Task<IReadOnlyList<GoogleHistoricalResult>> GetHistoricalMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct);

    Task<GoogleIdeasPage> GetIdeasAsync(GoogleIdeaSeed seed, string? pageToken, int pageSize, CancellationToken ct);
}

public interface IGoogleSearchConsole
{
    Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct);

    Task<IReadOnlyList<GoogleSearchQuery>> QueryAsync(string siteUrl, DateOnly start, DateOnly end, CancellationToken ct);
}

public interface IGoogleAdsAccountSettings
{
    Task<GoogleAdsAccount?> GetAsync(CancellationToken ct);

    Task SaveAsync(GoogleAdsAccount account, CancellationToken ct);

    Task<IReadOnlyList<string>> ListAccessibleCustomersAsync(CancellationToken ct);
}
