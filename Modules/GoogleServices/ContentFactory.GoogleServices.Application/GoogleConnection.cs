namespace ContentFactory.GoogleServices.Application;

public sealed record GoogleConnection(string Email, string DisplayName);

public sealed record GoogleConnectionStatus(bool IsConnected, GoogleConnection? Account, string Message);

public interface IGoogleAuthorizationService
{
    Task<GoogleConnectionStatus> GetStatusAsync(string clientId, CancellationToken ct);

    Task<GoogleConnectionStatus> ConnectAsync(string clientId, CancellationToken ct);

    Task DisconnectAsync(CancellationToken ct);
}
