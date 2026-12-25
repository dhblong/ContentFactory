using ContentFactory.GoogleServices.Application;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class GoogleServicesSettingsViewModelTests
{
    [Fact]
    public async Task Google_settings_saves_ads_account()
    {
        var accounts = new FakeAdsAccounts { Saved = new GoogleAdsAccount("1112223333", null), Accessible = ["1234567890", "2222222222"] };
        var vm = new GoogleServicesSettingsViewModel(new FakeGoogleAuthorization(), accounts, new FakeDialogService());
        await vm.Initialization;

        Assert.Equal("1112223333", vm.AdsCustomerId);
        await vm.LoadAdsAccountsCommand.ExecuteAsync(null);
        Assert.Equal(["1234567890", "2222222222"], vm.AdsCustomers);

        vm.AdsCustomerId = "123-456-7890";
        vm.AdsLoginCustomerId = " ";
        await vm.SaveAdsAccountCommand.ExecuteAsync(null);

        Assert.Equal(new GoogleAdsAccount("123-456-7890", null), accounts.Saved);
        Assert.Equal("Đã lưu tài khoản Google Ads.", vm.AdsAccountMessage);
    }

    [Fact]
    public async Task Invalid_ads_account_shows_the_reason()
    {
        var accounts = new FakeAdsAccounts { SaveError = new ArgumentException("Mã tài khoản Google Ads \"12\" phải có 10 chữ số, ví dụ 123-456-7890.") };
        var vm = new GoogleServicesSettingsViewModel(new FakeGoogleAuthorization(), accounts, new FakeDialogService());
        await vm.Initialization;
        vm.AdsCustomerId = "12";

        await vm.SaveAdsAccountCommand.ExecuteAsync(null);

        Assert.StartsWith("Mã tài khoản Google Ads \"12\"", vm.AdsAccountMessage);
    }

    [Fact]
    public async Task Listing_accounts_reports_google_errors()
    {
        var accounts = new FakeAdsAccounts { ListError = new GoogleApiException("Chưa đăng nhập Google.") };
        var vm = new GoogleServicesSettingsViewModel(new FakeGoogleAuthorization(), accounts, new FakeDialogService());
        await vm.Initialization;

        await vm.LoadAdsAccountsCommand.ExecuteAsync(null);

        Assert.Equal("Không tải được danh sách tài khoản: Chưa đăng nhập Google.", vm.AdsAccountMessage);
    }
}

internal sealed class FakeAdsAccounts : IGoogleAdsAccountSettings
{
    public GoogleAdsAccount? Saved { get; set; }

    public List<string> Accessible { get; init; } = [];

    public Exception? SaveError { get; init; }

    public Exception? ListError { get; init; }

    public Task<GoogleAdsAccount?> GetAsync(CancellationToken ct) => Task.FromResult(Saved);

    public Task SaveAsync(GoogleAdsAccount account, CancellationToken ct)
    {
        if (SaveError is not null)
        {
            return Task.FromException(SaveError);
        }

        Saved = account;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListAccessibleCustomersAsync(CancellationToken ct) =>
        ListError is null ? Task.FromResult<IReadOnlyList<string>>(Accessible) : Task.FromException<IReadOnlyList<string>>(ListError);
}

internal sealed class FakeGoogleAuthorization : IGoogleAuthorizationService
{
    public Task<GoogleOAuthClientInfo?> GetClientConfigurationAsync(CancellationToken ct) => Task.FromResult<GoogleOAuthClientInfo?>(null);

    public Task<GoogleOAuthClientInfo> ImportClientConfigurationAsync(string json, string fileName, CancellationToken ct) => throw new NotSupportedException();

    public Task<GoogleConnectionStatus> GetStatusAsync(CancellationToken ct) => Task.FromResult(new GoogleConnectionStatus(false, null, "Chưa kết nối Google."));

    public Task<GoogleConnectionStatus> ConnectAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<GoogleServiceCheckResult>> TestServicesAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task DisconnectAsync(CancellationToken ct) => throw new NotSupportedException();
}
