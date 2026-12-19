using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Diagnostics;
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
    private const string UserKey = "google-user";
    private const string ClientKey = "desktop-client";
    private const string UserInfoUrl = "https://openidconnect.googleapis.com/v1/userinfo";
    private const string RevokeUrl = "https://oauth2.googleapis.com/revoke";

    private static readonly string[] Scopes = ["openid", "email", "profile", SearchConsoleScope, GoogleAdsScope, MerchantScope];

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
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            initializer, Scopes, UserKey, usePkce: true, ct, tokenStore, new WindowsCodeReceiver());
        var account = await ReadAccountAsync(credential, ct);
        return new(true, account, "Đã đăng nhập Google; phiên sẽ được khôi phục tự động khi mở lại ứng dụng.");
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

    private UserCredential CreateCredential(DesktopClientConfiguration config, TokenResponse token)
    {
        var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = config.ClientId, ClientSecret = config.ClientSecret },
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

    private sealed record DesktopClientConfiguration(string FileName, string ProjectId, string ClientId, string ClientSecret);

    private sealed class WindowsCodeReceiver : ICodeReceiver
    {
        private readonly LocalServerCodeReceiver _receiver = new();

        public string RedirectUri => _receiver.RedirectUri;

        public Task<AuthorizationCodeResponseUrl> ReceiveCodeAsync(AuthorizationCodeRequestUrl url, CancellationToken taskCancellationToken)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url.ToString(),
                    UseShellExecute = true,
                });
            }
            catch (Exception directLaunchError) when (directLaunchError is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = $"\"{url}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    });
                }
                catch (Exception explorerLaunchError) when (explorerLaunchError is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    throw new InvalidOperationException(
                        "Windows không mở được đường dẫn đăng nhập. Hãy đặt Chrome, Edge hoặc Firefox làm trình duyệt mặc định rồi thử lại.",
                        new AggregateException(directLaunchError, explorerLaunchError));
                }
            }

            return _receiver.ReceiveCodeAsync(url, taskCancellationToken);
        }
    }
}
