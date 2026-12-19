using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Util.Store;
using ContentFactory.GoogleServices.Application;

namespace ContentFactory.GoogleServices.Infrastructure;

public sealed class GoogleAuthorizationService(IDataStore tokenStore, IHttpClientFactory clients) : IGoogleAuthorizationService
{
    public const string HttpClientName = "ContentFactory.GoogleServices";
    public const string GoogleAdsScope = "https://www.googleapis.com/auth/adwords";
    private const string UserKey = "google-ads-user";
    private const string UserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";
    private const string RevokeUrl = "https://oauth2.googleapis.com/revoke";

    private static readonly string[] Scopes = ["openid", "email", "profile", GoogleAdsScope];

    public async Task<GoogleConnectionStatus> GetStatusAsync(string clientId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return new(false, null, "Nhập OAuth Client ID để kết nối Google Ads.");
        }

        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        if (token?.RefreshToken is null)
        {
            return new(false, null, "Chưa kết nối Google.");
        }

        try
        {
            var credential = CreateCredential(clientId, token);
            return new(true, await ReadAccountAsync(credential, ct), "Đã kết nối Google Ads.");
        }
        catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_grant")
        {
            await tokenStore.DeleteAsync<TokenResponse>(UserKey);
            return new(false, null, "Phiên Google đã hết hiệu lực. Hãy kết nối lại.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
        {
            return new(false, null, $"Chưa kiểm tra được phiên Google: {ex.Message}");
        }
    }

    public async Task<GoogleConnectionStatus> ConnectAsync(string clientId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return new(false, null, "Cần OAuth Client ID của ứng dụng desktop trong Google Cloud Console.");
        }

        var initializer = new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = clientId.Trim(), ClientSecret = string.Empty },
            Scopes = Scopes,
            DataStore = tokenStore,
        };
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            initializer, Scopes, UserKey, usePkce: true, ct, tokenStore);
        var account = await ReadAccountAsync(credential, ct);
        return new(true, account, "Đã kết nối Google Ads; phiên sẽ được khôi phục tự động khi mở lại ứng dụng.");
    }

    public async Task DisconnectAsync(CancellationToken ct)
    {
        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        try
        {
            if (!string.IsNullOrWhiteSpace(token?.RefreshToken))
            {
                using var response = await clients.CreateClient(HttpClientName).PostAsync(
                    RevokeUrl, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token.RefreshToken }), ct);
            }
        }
        finally
        {
            await tokenStore.DeleteAsync<TokenResponse>(UserKey);
        }
    }

    private UserCredential CreateCredential(string clientId, TokenResponse token)
    {
        var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = clientId.Trim(), ClientSecret = string.Empty },
            Scopes = Scopes,
            DataStore = tokenStore,
        });
        return new UserCredential(flow, UserKey, token);
    }

    private async Task<GoogleConnection> ReadAccountAsync(UserCredential credential, CancellationToken ct)
    {
        var accessToken = await credential.GetAccessTokenForRequestAsync(UserInfoUrl, ct);
        using var request = new HttpRequestMessage(HttpMethod.Get, UserInfoUrl);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var info = await response.Content.ReadFromJsonAsync<GoogleUserInfo>(cancellationToken: ct)
            ?? throw new InvalidOperationException("Google không trả về thông tin tài khoản.");
        return new GoogleConnection(info.Email ?? string.Empty, info.Name ?? info.Email ?? "Google account");
    }

    private sealed record GoogleUserInfo(
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("name")] string? Name);
}
