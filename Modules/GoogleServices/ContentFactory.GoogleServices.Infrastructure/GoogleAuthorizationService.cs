using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Requests;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Util.Store;
using ContentFactory.GoogleServices.Application;

namespace ContentFactory.GoogleServices.Infrastructure;

public sealed class GoogleAuthorizationService(IDataStore tokenStore, IHttpClientFactory clients) : IGoogleAuthorizationService
{
    public const string HttpClientName = "ContentFactory.GoogleServices";
    public const string GoogleAdsScope = "https://www.googleapis.com/auth/adwords";
    public const string SearchConsoleScope = "https://www.googleapis.com/auth/webmasters.readonly";
    public const string MerchantScope = "https://www.googleapis.com/auth/content";
    private const string UserKey = GoogleApiClient.UserKey;
    private const string ClientKey = GoogleApiClient.ClientKey;
    private const string UserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";
    private const string RevokeUrl = "https://oauth2.googleapis.com/revoke";

    private static readonly string[] Scopes = GoogleApiClient.Scopes;

    public async Task<GoogleOAuthClientInfo?> GetClientConfigurationAsync(CancellationToken ct)
    {
        var client = await tokenStore.GetAsync<DesktopClientConfiguration>(ClientKey);
        return client is null ? null : new GoogleOAuthClientInfo(client.FileName, client.ProjectId, client.ClientId);
    }

    public async Task<GoogleOAuthClientInfo> ImportClientConfigurationAsync(string json, string fileName, CancellationToken ct)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("installed", out var installed))
        {
            throw new InvalidDataException("Tệp OAuth phải là loại Desktop app và có mục 'installed'.");
        }

        var clientId = ReadRequired(installed, "client_id");
        var clientSecret = ReadRequired(installed, "client_secret");
        var projectId = installed.TryGetProperty("project_id", out var project) ? project.GetString() ?? string.Empty : string.Empty;
        var config = new DesktopClientConfiguration(Path.GetFileName(fileName), projectId, clientId, clientSecret);
        await tokenStore.StoreAsync(ClientKey, config);
        await tokenStore.DeleteAsync<TokenResponse>(UserKey);
        return new GoogleOAuthClientInfo(config.FileName, config.ProjectId, config.ClientId);
    }

    private static string ReadRequired(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : throw new InvalidDataException($"Tệp OAuth Desktop thiếu trường '{name}'.");

    public async Task<GoogleConnectionStatus> GetStatusAsync(CancellationToken ct)
    {
        var config = await tokenStore.GetAsync<DesktopClientConfiguration>(ClientKey);
        if (config is null)
        {
            return new(false, null, "Hãy chọn tệp JSON OAuth Desktop trước.");
        }

        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        if (token?.RefreshToken is null)
        {
            return new(false, null, "Chưa kết nối Google.");
        }

        try
        {
            var credential = CreateCredential(config, token);
            return new(true, await ReadAccountAsync(credential, ct), "Đã đăng nhập Google; phiên được khôi phục.");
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

    public async Task<GoogleConnectionStatus> ConnectAsync(CancellationToken ct)
    {
        var config = await tokenStore.GetAsync<DesktopClientConfiguration>(ClientKey);
        if (config is null)
        {
            return new(false, null, "Hãy chọn tệp JSON OAuth Desktop trước.");
        }

        var initializer = new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = config.ClientId, ClientSecret = config.ClientSecret },
            Scopes = Scopes,
            DataStore = tokenStore,
        };
        UserCredential credential;
        try
        {
            credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
                initializer, Scopes, UserKey, usePkce: true, ct, tokenStore, new BrowserCodeReceiver());
        }
        catch (NotSupportedException ex)
        {
            throw new InvalidOperationException(
                "Windows không mở được trình duyệt để đăng nhập Google. Hãy đặt Chrome, Edge hoặc Firefox làm trình duyệt mặc định rồi thử lại.",
                ex);
        }

        var account = await ReadAccountAsync(credential, ct);
        return new(true, account, "Đã đăng nhập Google; phiên sẽ được khôi phục tự động khi mở lại ứng dụng.");
    }

    public async Task<IReadOnlyList<GoogleServiceCheckResult>> TestServicesAsync(CancellationToken ct)
    {
        var config = await tokenStore.GetAsync<DesktopClientConfiguration>(ClientKey);
        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        if (config is null || token?.RefreshToken is null)
        {
            return [
                new("Search Console", false, "Chưa đăng nhập Google."),
                new("Google Ads", false, "Chưa đăng nhập Google."),
                new("Merchant Center", false, "Chưa đăng nhập Google."),
            ];
        }

        var credential = CreateCredential(config, token);
        string accessToken;
        try
        {
            accessToken = await credential.GetAccessTokenForRequestAsync(null, ct);
        }
        catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_grant")
        {
            await tokenStore.DeleteAsync<TokenResponse>(UserKey);
            return AllFailed("Phiên Google đã hết hiệu lực. Hãy đăng nhập Google lại.");
        }
        catch (Exception ex) when (ex is TokenResponseException or HttpRequestException or IOException
            || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return AllFailed($"Không làm mới được phiên Google: {ex.Message}");
        }

        // Google's consent screen lets the user untick individual scopes; check what was actually granted.
        var granted = (credential.Token.Scope ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return
        [
            await CheckApiAsync("Search Console", SearchConsoleScope,
                "https://www.googleapis.com/webmasters/v3/sites", accessToken, "siteEntry", granted, ct),
            await CheckApiAsync("Google Ads", GoogleAdsScope,
                "https://googleads.googleapis.com/v26/customers:listAccessibleCustomers", accessToken, "resourceNames", granted, ct),
            await CheckApiAsync("Merchant Center", MerchantScope,
                "https://merchantapi.googleapis.com/accounts/v1/accounts?pageSize=1", accessToken, "accounts", granted, ct),
        ];
    }

    private static GoogleServiceCheckResult[] AllFailed(string message) =>
    [
        new("Search Console", false, message),
        new("Google Ads", false, message),
        new("Merchant Center", false, message),
    ];

    private async Task<GoogleServiceCheckResult> CheckApiAsync(
        string service, string scope, string url, string accessToken, string resultArrayName,
        IReadOnlyCollection<string> grantedScopes, CancellationToken ct)
    {
        if (grantedScopes.Count > 0 && !grantedScopes.Contains(scope))
        {
            return new(service, false,
                "Tài khoản chưa cấp quyền cho dịch vụ này. Hãy ngắt kết nối, đăng nhập lại và tích chọn quyền " + service + ".");
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new(service, false, $"HTTP {(int)response.StatusCode}: {GoogleApiClient.ExtractApiError(body)}");
            }

            using var document = JsonDocument.Parse(body);
            var count = document.RootElement.TryGetProperty(resultArrayName, out var values) && values.ValueKind == JsonValueKind.Array
                ? values.GetArrayLength()
                : 0;
            return new(service, true, $"Kết nối thành công; Google trả về {count} mục.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(service, false, "Hết thời gian chờ phản hồi từ Google.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            return new(service, false, ex.Message);
        }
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

    private UserCredential CreateCredential(DesktopClientConfiguration config, TokenResponse token) =>
        GoogleApiClient.CreateCredential(tokenStore, config, token);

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

    // Giữ là kiểu lồng ở đây: kho token dùng tên đầy đủ của kiểu làm khóa, đổi chỗ sẽ mất cấu hình đã lưu.
    internal sealed record DesktopClientConfiguration(string FileName, string ProjectId, string ClientId, string ClientSecret);
}
