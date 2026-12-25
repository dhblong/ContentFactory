using System.Net.Http.Headers;
using System.Text.Json;
using ContentFactory.GoogleServices.Application;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Util.Store;

namespace ContentFactory.GoogleServices.Infrastructure;

/// <summary>Phiên đăng nhập, gửi HTTP và đọc lỗi dùng chung cho các API Google.</summary>
internal sealed class GoogleApiClient(IDataStore tokenStore, IHttpClientFactory clients)
{
    internal const string UserKey = "google-user";
    internal const string ClientKey = "desktop-client";

    internal static readonly string[] Scopes =
    [
        "openid", "email", "profile",
        GoogleAuthorizationService.SearchConsoleScope, GoogleAuthorizationService.GoogleAdsScope, GoogleAuthorizationService.MerchantScope,
    ];

    public async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        var config = await tokenStore.GetAsync<GoogleAuthorizationService.DesktopClientConfiguration>(ClientKey);
        var token = await tokenStore.GetAsync<TokenResponse>(UserKey);
        if (config is null || token?.RefreshToken is null)
        {
            throw new GoogleApiException("Chưa đăng nhập Google. Vào Cài đặt → Google để đăng nhập.");
        }

        try
        {
            return await CreateCredential(tokenStore, config, token).GetAccessTokenForRequestAsync(null, ct);
        }
        catch (TokenResponseException ex) when (ex.Error?.Error == "invalid_grant")
        {
            await tokenStore.DeleteAsync<TokenResponse>(UserKey);
            throw new GoogleApiException("Phiên Google đã hết hiệu lực. Vào Cài đặt → Google để đăng nhập lại.");
        }
        catch (Exception ex) when (ex is TokenResponseException or HttpRequestException or IOException
            || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new GoogleApiException($"Không làm mới được phiên Google: {ex.Message}");
        }
    }

    public HttpRequestMessage CreateRequest(HttpMethod method, string url, string accessToken, object? jsonBody = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (jsonBody is not null)
        {
            request.Content = JsonContent(jsonBody);
        }

        return request;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await clients.CreateClient(GoogleAuthorizationService.HttpClientName).SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new GoogleApiException("Hết thời gian chờ phản hồi từ Google.");
        }
        catch (HttpRequestException ex)
        {
            throw new GoogleApiException($"Không kết nối được Google: {ex.Message}");
        }
    }

    /// <summary>Đọc JSON của phản hồi thành công; phản hồi lỗi thành <see cref="GoogleApiException"/> có mô tả tiếng Việt.</summary>
    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, string service, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new GoogleApiException($"{service} từ chối yêu cầu (HTTP {(int)response.StatusCode}): {ExtractApiError(body)}");
        }

        try
        {
            return JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
        }
        catch (JsonException)
        {
            throw new GoogleApiException($"{service} trả về dữ liệu không đọc được.");
        }
    }

    internal static StringContent JsonContent(object body) =>
        new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");

    internal static UserCredential CreateCredential(
        IDataStore tokenStore, GoogleAuthorizationService.DesktopClientConfiguration config, TokenResponse token)
    {
        var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets { ClientId = config.ClientId, ClientSecret = config.ClientSecret },
            Scopes = Scopes,
            DataStore = tokenStore,
        });
        return new UserCredential(flow, UserKey, token);
    }

    internal static string ExtractApiError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error)
                && FindGoogleAdsError(error) is { } adsError)
            {
                return adsError;
            }

            if (document.RootElement.TryGetProperty("error", out error)
                && error.ValueKind == JsonValueKind.Object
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

    internal static long? ReadInt64(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value))
        {
            return null;
        }

        // Google trả int64 dạng chuỗi trong JSON.
        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt64(out var number) => number,
            JsonValueKind.Number => (long)Math.Round(value.GetDouble()),
            JsonValueKind.String when long.TryParse(value.GetString(), out var parsed) => parsed,
            _ => null,
        };
    }

    // Google Ads hides the real reason (e.g. NOT_ADS_USER) under error.details[].errors[].errorCode;
    // the top-level message is a generic "missing authentication credential".
    private static string? FindGoogleAdsError(JsonElement error)
    {
        if (error.ValueKind != JsonValueKind.Object
            || !error.TryGetProperty("details", out var details) || details.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var detail in details.EnumerateArray())
        {
            if (!detail.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var adsError in errors.EnumerateArray())
            {
                if (!adsError.TryGetProperty("errorCode", out var errorCode) || errorCode.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var code = errorCode.EnumerateObject().Select(p => p.Value.GetString()).FirstOrDefault(v => !string.IsNullOrEmpty(v));
                if (code is null)
                {
                    continue;
                }

                var raw = adsError.TryGetProperty("message", out var m) ? m.GetString() : null;
                return $"{code} — {DescribeGoogleAdsError(code) ?? raw ?? "Google Ads từ chối yêu cầu."}";
            }
        }

        return null;
    }

    private static string? DescribeGoogleAdsError(string code) => code switch
    {
        "NOT_ADS_USER" =>
            "Gmail đang đăng nhập chưa được thêm vào tài khoản Google Ads nào. Hãy đăng nhập bằng Gmail có quyền vào Google Ads, "
            + "hoặc mời Gmail này trong Google Ads > Công cụ > Quyền truy cập và bảo mật.",
        "TWO_STEP_VERIFICATION_NOT_ENROLLED" =>
            "Gmail này cần bật xác minh 2 bước để dùng Google Ads API. Bật xong hãy ngắt kết nối và đăng nhập lại.",
        "OAUTH_TOKEN_INVALID" or "OAUTH_TOKEN_EXPIRED" or "OAUTH_TOKEN_REVOKED" or "OAUTH_TOKEN_DISABLED"
            or "GOOGLE_ACCOUNT_COOKIE_INVALID" =>
            "Phiên Google không còn hợp lệ. Hãy ngắt kết nối và đăng nhập lại.",
        "USER_PERMISSION_DENIED" =>
            "Gmail không có quyền vào tài khoản Google Ads này. Nếu tài khoản nằm dưới tài khoản quản lý (MCC), cần đăng nhập bằng Gmail của tài khoản quản lý.",
        "CLOUD_PROJECT_NOT_APPROVED_FOR_PRODUCTION" =>
            "Project Google Cloud mới chỉ có quyền Test. Hãy xin quyền Google Ads API ở trang Google Ads API Overview của project.",
        "CUSTOMER_NOT_ENABLED" => "Tài khoản Google Ads chưa được kích hoạt hoặc đã bị hủy.",
        "RESOURCE_EXHAUSTED" => "Google Ads đang giới hạn số lần gọi. Hãy thử lại sau ít phút.",
        _ => null,
    };
}
