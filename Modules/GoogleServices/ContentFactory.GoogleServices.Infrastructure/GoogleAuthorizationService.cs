using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Diagnostics;
using System.Globalization;
using System.Text;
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
        var accessToken = await credential.GetAccessTokenForRequestAsync(null, ct);
        var results = new List<GoogleServiceCheckResult>(3)
        {
            await CheckApiAsync("Search Console", "https://www.googleapis.com/webmasters/v3/sites", accessToken, "siteEntry", ct),
        };

        results.Add(await CheckApiAsync(
            "Google Ads", "https://googleads.googleapis.com/v26/customers:listAccessibleCustomers",
            accessToken, "resourceNames", ct));

        results.Add(await CheckApiAsync(
            "Merchant Center", "https://merchantapi.googleapis.com/accounts/v1/accounts?pageSize=1",
            accessToken, "accounts", ct));
        return results;
    }

    public async Task<IReadOnlyList<GoogleKeywordIdea>> GetKeywordIdeasAsync(GoogleKeywordIdeaRequest request, CancellationToken ct)
    {
        var customerId = new string(request.CustomerId.Where(char.IsDigit).ToArray());
        if (customerId.Length != 10)
        {
            throw new ArgumentException("Mã tài khoản Google Ads phải gồm 10 chữ số.", nameof(request));
        }

        var keywords = request.SeedKeywords.Select(keyword => keyword.Trim()).Where(keyword => keyword.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        if (keywords.Length > 20 || (keywords.Length == 0 && url is null))
        {
            throw new ArgumentException("Nhập từ 1 đến 20 từ khóa gốc hoặc cung cấp URL website.", nameof(request));
        }

        if (url is not null
            && (!Uri.TryCreate(url, UriKind.Absolute, out var seedUri)
                || seedUri.Scheme is not ("http" or "https")))
        {
            throw new ArgumentException("URL phải bắt đầu bằng http:// hoặc https://.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.LanguageId) || string.IsNullOrWhiteSpace(request.GeoTargetId)
            || !request.LanguageId.All(char.IsDigit) || !request.GeoTargetId.All(char.IsDigit))
        {
            throw new ArgumentException("Mã ngôn ngữ và mã khu vực chỉ được chứa chữ số.", nameof(request));
        }

        var config = await tokenStore.GetAsync<DesktopClientConfiguration>(ClientKey);
        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        if (config is null || token?.RefreshToken is null)
        {
            throw new InvalidOperationException("Hãy đăng nhập Google trước khi lấy gợi ý từ khóa.");
        }

        var credential = CreateCredential(config, token);
        var accessToken = await credential.GetAccessTokenForRequestAsync(null, ct);
        object seed = url is not null && keywords.Length > 0
            ? new { keywordAndUrlSeed = new { keywords, url } }
            : url is not null
                ? new { urlSeed = new { url } }
                : new { keywordSeed = new { keywords } };
        var payload = new Dictionary<string, object>
        {
            ["language"] = $"languageConstants/{request.LanguageId.Trim()}",
            ["geoTargetConstants"] = new[] { $"geoTargetConstants/{request.GeoTargetId.Trim()}" },
            ["includeAdultKeywords"] = false,
            ["keywordPlanNetwork"] = "GOOGLE_SEARCH",
            ["pageSize"] = 100,
        };
        foreach (var property in JsonSerializer.SerializeToElement(seed).EnumerateObject())
        {
            payload[property.Name] = property.Value.Clone();
        }

        using var apiRequest = new HttpRequestMessage(HttpMethod.Post,
            $"https://googleads.googleapis.com/v26/customers/{customerId}:generateKeywordIdeas");
        apiRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (!string.IsNullOrWhiteSpace(request.LoginCustomerId))
        {
            var loginCustomerId = new string(request.LoginCustomerId.Where(char.IsDigit).ToArray());
            if (loginCustomerId.Length != 10)
            {
                throw new ArgumentException("Mã tài khoản quản lý phải gồm 10 chữ số.", nameof(request));
            }

            apiRequest.Headers.TryAddWithoutValidation("login-customer-id", loginCustomerId);
        }

        apiRequest.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await clients.CreateClient(HttpClientName).SendAsync(apiRequest, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Google Ads từ chối yêu cầu (HTTP {(int)response.StatusCode}): {ExtractApiError(body)}");
        }

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return results.EnumerateArray().Select(result =>
        {
            var metrics = result.TryGetProperty("keywordIdeaMetrics", out var metricsElement) ? metricsElement : default;
            return new GoogleKeywordIdea(
                result.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : string.Empty,
                ReadInt64(metrics, "avgMonthlySearches"),
                metrics.ValueKind == JsonValueKind.Object && metrics.TryGetProperty("competition", out var competition)
                    ? competition.GetString() ?? "UNKNOWN" : "UNKNOWN",
                ReadInt32(metrics, "competitionIndex"),
                MicrosToCurrency(metrics, "lowTopOfPageBidMicros"),
                MicrosToCurrency(metrics, "highTopOfPageBidMicros"));
        }).ToArray();
    }

    private static long? ReadInt64(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out var value)
            ? value.ValueKind == JsonValueKind.String && long.TryParse(value.GetString(), CultureInfo.InvariantCulture, out var parsedString)
                ? parsedString : value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var parsedNumber) ? parsedNumber : null
            : null;

    private static int? ReadInt32(JsonElement element, string propertyName)
    {
        var value = ReadInt64(element, propertyName);
        return value is >= int.MinValue and <= int.MaxValue ? (int)value.Value : null;
    }

    private static decimal? MicrosToCurrency(JsonElement element, string propertyName)
    {
        var value = ReadInt64(element, propertyName);
        return value is null ? null : value.Value / 1_000_000m;
    }

    private async Task<GoogleServiceCheckResult> CheckApiAsync(
        string service, string url, string accessToken, string resultArrayName, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await clients.CreateClient(HttpClientName).SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new(service, false, $"HTTP {(int)response.StatusCode}: {ExtractApiError(body)}");
            }

            using var document = JsonDocument.Parse(body);
            var count = document.RootElement.TryGetProperty(resultArrayName, out var values) && values.ValueKind == JsonValueKind.Array
                ? values.GetArrayLength()
                : 0;
            return new(service, true, $"Kết nối thành công; Google trả về {count} mục.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException)
        {
            return new(service, false, ex.Message);
        }
    }

    private static string ExtractApiError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error)
                && error.TryGetProperty("message", out var message)
                && message.GetString() is { Length: > 0 } text)
            {
                return text;
            }
        }
        catch (JsonException)
        {
            // Keep a short response excerpt when the server does not return JSON.
        }

        return string.IsNullOrWhiteSpace(body) ? "Google từ chối yêu cầu." : body[..Math.Min(body.Length, 240)];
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
