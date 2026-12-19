namespace ContentFactory.GoogleServices.Application;

public sealed record GoogleConnection(string Email, string DisplayName);

public sealed record GoogleOAuthClientInfo(string FileName, string ProjectId, string ClientId);

public sealed record GoogleConnectionStatus(bool IsConnected, GoogleConnection? Account, string Message);

public sealed record GoogleServiceCheckResult(string Service, bool IsSuccess, string Message);

public sealed record GoogleKeywordIdea(string Keyword, long? AverageMonthlySearches, string Competition, int? CompetitionIndex, decimal? LowTopOfPageBid, decimal? HighTopOfPageBid);

public sealed record GoogleKeywordIdeaRequest(
    string CustomerId,
    IReadOnlyList<string> SeedKeywords,
    string? Url,
    string LanguageId,
    string GeoTargetId,
    string? LoginCustomerId = null);

public interface IGoogleAuthorizationService
{
    Task<GoogleOAuthClientInfo?> GetClientConfigurationAsync(CancellationToken ct);

    Task<GoogleOAuthClientInfo> ImportClientConfigurationAsync(string json, string fileName, CancellationToken ct);

    Task<GoogleConnectionStatus> GetStatusAsync(CancellationToken ct);

    Task<GoogleConnectionStatus> ConnectAsync(CancellationToken ct);

    Task<IReadOnlyList<GoogleServiceCheckResult>> TestServicesAsync(CancellationToken ct);

    Task<IReadOnlyList<GoogleKeywordIdea>> GetKeywordIdeasAsync(GoogleKeywordIdeaRequest request, CancellationToken ct);

    Task DisconnectAsync(CancellationToken ct);
}
