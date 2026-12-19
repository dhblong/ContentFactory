namespace ContentFactory.GoogleServices.Application;

public sealed record GoogleConnection(string Email, string DisplayName);

public sealed record GoogleOAuthClientInfo(string FileName, string ProjectId, string ClientId);

public sealed record GoogleConnectionStatus(bool IsConnected, GoogleConnection? Account, string Message);

public sealed record GoogleServiceCheckResult(string Service, bool IsSuccess, string Message);

public interface IGoogleAuthorizationService
{
    Task<GoogleOAuthClientInfo?> GetClientConfigurationAsync(CancellationToken ct);

    Task<GoogleOAuthClientInfo> ImportClientConfigurationAsync(string json, string fileName, CancellationToken ct);

    Task<GoogleConnectionStatus> GetStatusAsync(CancellationToken ct);

    Task<GoogleConnectionStatus> ConnectAsync(CancellationToken ct);

    Task<string> GetGoogleAdsDeveloperTokenAsync(CancellationToken ct);

    Task SaveGoogleAdsDeveloperTokenAsync(string developerToken, CancellationToken ct);

    Task<IReadOnlyList<GoogleServiceCheckResult>> TestServicesAsync(string googleAdsDeveloperToken, CancellationToken ct);

    Task DisconnectAsync(CancellationToken ct);
}
