using System.Net;
using System.Net.Http;
using System.Text;
using ContentFactory.GoogleServices.Infrastructure;
using Google.Apis.Auth.OAuth2.Requests;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class GoogleAuthorizationServiceTests
{
    [Fact]
    public async Task Browser_receiver_launches_the_built_authorization_url()
    {
        string? launched = null;
        using var cts = new CancellationTokenSource();
        var receiver = new BrowserCodeReceiver(url =>
        {
            launched = url;
            cts.Cancel();
            return true;
        });
        var request = new GoogleAuthorizationCodeRequestUrl(new Uri("https://accounts.google.com/o/oauth2/v2/auth"))
        {
            ClientId = "id",
            RedirectUri = receiver.RedirectUri,
            Scope = "openid email",
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => receiver.ReceiveCodeAsync(request, cts.Token));

        Assert.NotNull(launched);
        Assert.StartsWith("https://accounts.google.com/o/oauth2/v2/auth?", launched);
        Assert.Contains("client_id=id", launched);
    }

    [Fact]
    public async Task Browser_receiver_reports_failure_when_no_browser_opens()
    {
        var receiver = new BrowserCodeReceiver(_ => false);
        var request = new GoogleAuthorizationCodeRequestUrl(new Uri("https://accounts.google.com/o/oauth2/v2/auth"))
        {
            ClientId = "id",
            RedirectUri = receiver.RedirectUri,
        };

        await Assert.ThrowsAsync<NotSupportedException>(() => receiver.ReceiveCodeAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Service_check_reports_scope_not_granted_without_calling_the_api()
    {
        var handler = new RecordingHandler(_ => Json("""{"siteEntry":[{}]}"""));
        var service = await CreateConnectedServiceAsync(handler, GoogleAuthorizationService.SearchConsoleScope);

        var results = await service.TestServicesAsync(CancellationToken.None);

        Assert.True(results.Single(r => r.Service == "Search Console").IsSuccess);
        var ads = results.Single(r => r.Service == "Google Ads");
        Assert.False(ads.IsSuccess);
        Assert.Contains("chưa cấp quyền", ads.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(handler.Requests, uri => uri.Host == "googleads.googleapis.com");
    }

    [Fact]
    public async Task Service_check_keeps_other_results_when_one_service_times_out()
    {
        var handler = new RecordingHandler(uri => uri.Host == "googleads.googleapis.com"
            ? throw new TaskCanceledException("timeout")
            : Json("""{"siteEntry":[],"accounts":[]}"""));
        var service = await CreateConnectedServiceAsync(handler,
            GoogleAuthorizationService.SearchConsoleScope, GoogleAuthorizationService.GoogleAdsScope, GoogleAuthorizationService.MerchantScope);

        var results = await service.TestServicesAsync(CancellationToken.None);

        Assert.Equal(3, results.Count);
        Assert.False(results.Single(r => r.Service == "Google Ads").IsSuccess);
        Assert.True(results.Single(r => r.Service == "Search Console").IsSuccess);
        Assert.True(results.Single(r => r.Service == "Merchant Center").IsSuccess);
    }

    [Theory]
    [InlineData("authenticationError", "NOT_ADS_USER", "chưa được thêm vào tài khoản Google Ads")]
    [InlineData("authenticationError", "TWO_STEP_VERIFICATION_NOT_ENROLLED", "xác minh 2 bước")]
    [InlineData("authorizationError", "USER_PERMISSION_DENIED", "tài khoản quản lý")]
    public async Task Google_ads_check_explains_the_error_code(string category, string code, string expected)
    {
        var body = $$$"""
            {"error":{"code":401,"message":"Request is missing required authentication credential.","status":"UNAUTHENTICATED",
             "details":[{"@type":"type.googleapis.com/google.ads.googleads.v26.errors.GoogleAdsFailure",
               "errors":[{"errorCode":{"{{{category}}}":"{{{code}}}"},"message":"Raw Google message."}]}]}}
            """;
        var handler = new RecordingHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        });
        var service = await CreateConnectedServiceAsync(handler, GoogleAuthorizationService.GoogleAdsScope);

        var ads = (await service.TestServicesAsync(CancellationToken.None)).Single(r => r.Service == "Google Ads");

        Assert.False(ads.IsSuccess);
        Assert.Contains(code, ads.Message);
        Assert.Contains(expected, ads.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<GoogleAuthorizationService> CreateConnectedServiceAsync(RecordingHandler handler, params string[] scopes)
    {
        var store = await GoogleFakes.CreateConnectedStoreAsync(scopes);
        return new GoogleAuthorizationService(store, new HandlerClientFactory(handler));
    }

    private static HttpResponseMessage Json(string body) => GoogleFakes.Json(body);
}
