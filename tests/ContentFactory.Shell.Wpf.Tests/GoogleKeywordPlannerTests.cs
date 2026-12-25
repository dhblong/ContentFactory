using System.Net;
using System.Net.Http;
using System.Text.Json;
using ContentFactory.GoogleServices.Application;
using ContentFactory.GoogleServices.Infrastructure;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class GoogleKeywordPlannerTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Historical_metrics_posts_vietnam_geo_and_language_and_maps_close_variants()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("""
            {"results":[{"text":"đèn ngủ","closeVariants":["den ngu","đèn ngũ"],
              "keywordMetrics":{"competition":"MEDIUM","avgMonthlySearches":"2900","competitionIndex":"40",
                "lowTopOfPageBidMicros":"1200000","highTopOfPageBidMicros":"5300000"}},
             {"text":"đèn hiếm"}]}
            """));
        var planner = await CreatePlannerAsync(handler, new GoogleAdsAccount("1234567890", "9876543210"));

        var results = await planner.GetHistoricalMetricsAsync(["đèn ngủ", "đèn hiếm"], _ct);

        var request = Assert.Single(handler.Captured);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://googleads.googleapis.com/v26/customers/1234567890:generateKeywordHistoricalMetrics", request.Uri.AbsoluteUri);
        Assert.Equal("9876543210", request.Headers["login-customer-id"]);
        Assert.False(request.Headers.ContainsKey("developer-token"));
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("languageConstants/1040", body.RootElement.GetProperty("language").GetString());
        Assert.Equal("geoTargetConstants/2704", body.RootElement.GetProperty("geoTargetConstants")[0].GetString());
        Assert.Equal("GOOGLE_SEARCH", body.RootElement.GetProperty("keywordPlanNetwork").GetString());
        Assert.Equal(["đèn ngủ", "đèn hiếm"], body.RootElement.GetProperty("keywords").EnumerateArray().Select(e => e.GetString()));

        Assert.Equal(new GoogleKeywordMetrics(2900, "MEDIUM", 40, 1_200_000, 5_300_000), results[0].Metrics);
        Assert.Equal(["den ngu", "đèn ngũ"], results[0].CloseVariants);
        Assert.Equal(new GoogleKeywordMetrics(null, null, null, null, null), results[1].Metrics);
    }

    [Fact]
    public async Task Ideas_request_uses_url_seed_and_page_token()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("""
            {"results":[{"text":"đèn trang trí","keywordIdeaMetrics":{"avgMonthlySearches":"12100","competition":"HIGH"}}],
             "nextPageToken":"p2"}
            """));
        var planner = await CreatePlannerAsync(handler, new GoogleAdsAccount("1234567890", null));

        var page = await planner.GetIdeasAsync(new GoogleIdeaSeed("url", [], "https://example.vn/den", null), "p1", 1000, _ct);

        var request = Assert.Single(handler.Captured);
        Assert.EndsWith("/customers/1234567890:generateKeywordIdeas", request.Uri.AbsoluteUri);
        Assert.False(request.Headers.ContainsKey("login-customer-id"));
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("https://example.vn/den", body.RootElement.GetProperty("urlSeed").GetProperty("url").GetString());
        Assert.Equal("p1", body.RootElement.GetProperty("pageToken").GetString());
        Assert.Equal(1000, body.RootElement.GetProperty("pageSize").GetInt32());
        var idea = Assert.Single(page.Ideas);
        Assert.Equal("đèn trang trí", idea.Text);
        Assert.Equal(12100, idea.Metrics.AvgMonthlySearches);
        Assert.Equal("p2", page.NextPageToken);
    }

    [Fact]
    public async Task Planner_without_account_throws_with_settings_hint()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("{}"));
        var planner = await CreatePlannerAsync(handler, null);

        var error = await Assert.ThrowsAsync<GoogleApiException>(() => planner.GetHistoricalMetricsAsync(["đèn"], _ct));

        Assert.Equal("Chưa chọn tài khoản Google Ads. Vào Cài đặt → Google để chọn.", error.Message);
        Assert.Empty(handler.Captured);
    }

    [Theory]
    [InlineData("authenticationError", "NOT_ADS_USER", "chưa được thêm vào tài khoản Google Ads")]
    [InlineData("authenticationError", "TWO_STEP_VERIFICATION_NOT_ENROLLED", "xác minh 2 bước")]
    [InlineData("authorizationError", "USER_PERMISSION_DENIED", "tài khoản quản lý")]
    public async Task Planner_error_code_message_is_vietnamese(string category, string code, string expected)
    {
        var body = $$$"""
            {"error":{"code":401,"message":"Request is missing required authentication credential.","status":"UNAUTHENTICATED",
             "details":[{"errors":[{"errorCode":{"{{{category}}}":"{{{code}}}"},"message":"Raw Google message."}]}]}}
            """;
        var handler = new RecordingHandler(_ => GoogleFakes.Json(body, HttpStatusCode.Unauthorized));
        var planner = await CreatePlannerAsync(handler, new GoogleAdsAccount("1234567890", null));

        var error = await Assert.ThrowsAsync<GoogleApiException>(() => planner.GetHistoricalMetricsAsync(["đèn"], _ct));

        Assert.Contains(code, error.Message);
        Assert.Contains(expected, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Planner_without_google_sign_in_throws_vietnamese_message()
    {
        var store = new MemoryDataStore();
        var handler = new RecordingHandler(_ => GoogleFakes.Json("{}"));
        var accounts = new GoogleAdsAccountSettings(store, new HandlerClientFactory(handler));
        await accounts.SaveAsync(new GoogleAdsAccount("1234567890", null), _ct);
        var planner = new GoogleKeywordPlanner(store, new HandlerClientFactory(handler), accounts, NoWaitThrottle());

        var error = await Assert.ThrowsAsync<GoogleApiException>(() => planner.GetHistoricalMetricsAsync(["đèn"], _ct));

        Assert.Contains("Chưa đăng nhập Google", error.Message);
    }

    [Theory]
    [InlineData("123-456-7890", "1234567890")]
    [InlineData(" 123 456 7890 ", "1234567890")]
    public async Task Account_ids_are_normalized_to_10_digits(string input, string expected)
    {
        var store = new MemoryDataStore();
        var accounts = new GoogleAdsAccountSettings(store, new HandlerClientFactory(new RecordingHandler(_ => GoogleFakes.Json("{}"))));

        await accounts.SaveAsync(new GoogleAdsAccount(input, input), _ct);

        Assert.Equal(new GoogleAdsAccount(expected, expected), await accounts.GetAsync(_ct));
        await Assert.ThrowsAsync<ArgumentException>(() => accounts.SaveAsync(new GoogleAdsAccount("12345", null), _ct));
    }

    [Fact]
    public async Task Accessible_customers_are_listed_as_ids()
    {
        var handler = new RecordingHandler(_ => GoogleFakes.Json("""{"resourceNames":["customers/1234567890","customers/2222222222"]}"""));
        var store = await GoogleFakes.CreateConnectedStoreAsync(GoogleAuthorizationService.GoogleAdsScope);
        var accounts = new GoogleAdsAccountSettings(store, new HandlerClientFactory(handler));

        var ids = await accounts.ListAccessibleCustomersAsync(_ct);

        Assert.Equal(["1234567890", "2222222222"], ids);
        Assert.Equal("https://googleads.googleapis.com/v26/customers:listAccessibleCustomers", handler.Captured.Single().Uri.AbsoluteUri);
    }

    internal static GoogleAdsThrottle NoWaitThrottle()
    {
        var time = new ManualTime();
        return new GoogleAdsThrottle(time, time.Delay);
    }

    private static async Task<GoogleKeywordPlanner> CreatePlannerAsync(RecordingHandler handler, GoogleAdsAccount? account)
    {
        var store = await GoogleFakes.CreateConnectedStoreAsync(GoogleAuthorizationService.GoogleAdsScope);
        var clients = new HandlerClientFactory(handler);
        var accounts = new GoogleAdsAccountSettings(store, clients);
        if (account is not null)
        {
            await accounts.SaveAsync(account, CancellationToken.None);
        }

        return new GoogleKeywordPlanner(store, clients, accounts, NoWaitThrottle());
    }
}
