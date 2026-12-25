using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.GoogleServices.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class GoogleServicesSettingsViewModel : ObservableObject
{
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);
    private readonly IGoogleAuthorizationService _authorization;
    private readonly IGoogleAdsAccountSettings _adsAccounts;
    private readonly IDialogService _dialogs;

    public GoogleServicesSettingsViewModel(IGoogleAuthorizationService authorization, IGoogleAdsAccountSettings adsAccounts, IDialogService dialogs)
    {
        _authorization = authorization;
        _adsAccounts = adsAccounts;
        _dialogs = dialogs;
        Initialization = Task.WhenAll(RefreshStatusAsync(), LoadAdsAccountAsync());
    }

    /// <summary>Completes when the saved session and Ads account have been read.</summary>
    public Task Initialization { get; }

    /// <summary>Ids the signed-in Gmail can open, filled by "Tải danh sách"; the box stays editable.</summary>
    public ObservableCollection<string> AdsCustomers { get; } = [];

    [ObservableProperty]
    public partial string AdsCustomerId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AdsLoginCustomerId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AdsAccountMessage { get; private set; } = "Chọn tài khoản Google Ads dùng để tra lượng tìm kiếm.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadAdsAccountsCommand), nameof(SaveAdsAccountCommand))]
    public partial bool IsAdsBusy { get; private set; }

    private bool CanUseAdsAccount() => !IsAdsBusy;

    [RelayCommand(CanExecute = nameof(CanUseAdsAccount))]
    private async Task LoadAdsAccountsAsync()
    {
        IsAdsBusy = true;
        AdsAccountMessage = "Đang tải danh sách tài khoản…";
        try
        {
            var ids = await _adsAccounts.ListAccessibleCustomersAsync(CancellationToken.None);
            AdsCustomers.Clear();
            foreach (var id in ids)
            {
                AdsCustomers.Add(id);
            }

            AdsAccountMessage = ids.Count == 0
                ? "Gmail này chưa vào được tài khoản Google Ads nào."
                : $"Tìm thấy {ids.Count} tài khoản. Chọn một rồi bấm Lưu.";
        }
        catch (Exception ex)
        {
            AdsAccountMessage = $"Không tải được danh sách tài khoản: {ex.Message}";
        }
        finally
        {
            IsAdsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseAdsAccount))]
    private async Task SaveAdsAccountAsync()
    {
        IsAdsBusy = true;
        try
        {
            var login = string.IsNullOrWhiteSpace(AdsLoginCustomerId) ? null : AdsLoginCustomerId.Trim();
            await _adsAccounts.SaveAsync(new GoogleAdsAccount(AdsCustomerId.Trim(), login), CancellationToken.None);
            AdsAccountMessage = "Đã lưu tài khoản Google Ads.";
        }
        catch (Exception ex)
        {
            AdsAccountMessage = ex is ArgumentException arg ? arg.Message.Split(" (Parameter", 2)[0] : $"Không lưu được: {ex.Message}";
        }
        finally
        {
            IsAdsBusy = false;
        }
    }

    private async Task LoadAdsAccountAsync()
    {
        try
        {
            if (await _adsAccounts.GetAsync(CancellationToken.None) is { } account)
            {
                AdsCustomerId = account.CustomerId;
                AdsLoginCustomerId = account.LoginCustomerId ?? string.Empty;
            }
        }
        catch (Exception ex)
        {
            AdsAccountMessage = $"Không đọc được tài khoản Google Ads đã lưu: {ex.Message}";
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(LoadClientConfigurationCommand))]
    public partial string ClientFileName { get; private set; } = "Chưa chọn tệp JSON";

    [ObservableProperty]
    public partial string ClientProjectId { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ClientId { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    public partial bool IsConfigured { get; private set; }

    [ObservableProperty]
    public partial string StatusMessage { get; private set; } = "Đang kiểm tra phiên Google…";

    [ObservableProperty]
    public partial string? AccountEmail { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestServicesCommand))]
    public partial bool IsConnected { get; private set; }

    [ObservableProperty]
    public partial string SearchConsoleTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    public partial string GoogleAdsTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    public partial string MerchantCenterTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(LoadClientConfigurationCommand), nameof(TestServicesCommand))]
    public partial bool IsBusy { get; private set; }

    [RelayCommand(CanExecute = nameof(CanLoadClientConfiguration))]
    private async Task LoadClientConfigurationAsync()
    {
        var path = _dialogs.PickGoogleOAuthClientFile();
        if (path is null)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Đang đọc cấu hình OAuth Desktop…";
        try
        {
            var json = await File.ReadAllTextAsync(path);
            var config = await _authorization.ImportClientConfigurationAsync(json, Path.GetFileName(path), CancellationToken.None);
            Apply(config);
            IsConnected = false;
            AccountEmail = null;
            StatusMessage = "Đã nạp và mã hóa cấu hình OAuth Desktop trên máy này.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Không đọc được tệp OAuth: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanLoadClientConfiguration() => !IsBusy;

    private bool CanConnect() => !IsBusy && IsConfigured;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        if (!IsConfigured)
        {
            StatusMessage = "Chọn tệp OAuth JSON loại Desktop app trước.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Đang mở trình duyệt để xác thực với Google…";
        // The loopback listener waits for Google's redirect; an abandoned browser tab must not lock the tab forever.
        using var timeout = new CancellationTokenSource(SignInTimeout);
        try
        {
            var status = await _authorization.ConnectAsync(timeout.Token);
            Apply(status);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            IsConnected = false;
            AccountEmail = null;
            StatusMessage = "Hết thời gian chờ đăng nhập Google. Hãy bấm Đăng nhập Google để thử lại.";
        }
        catch (Exception ex)
        {
            IsConnected = false;
            AccountEmail = null;
            StatusMessage = $"Không kết nối được Google: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDisconnect() => !IsBusy && IsConnected;

    private bool CanTestServices() => !IsBusy && IsConnected;

    [RelayCommand(CanExecute = nameof(CanTestServices))]
    private async Task TestServicesAsync()
    {
        IsBusy = true;
        SearchConsoleTestMessage = "Đang kiểm tra…";
        GoogleAdsTestMessage = "Đang kiểm tra…";
        MerchantCenterTestMessage = "Đang kiểm tra…";
        try
        {
            var results = await _authorization.TestServicesAsync(CancellationToken.None);
            foreach (var result in results)
            {
                var text = $"{(result.IsSuccess ? "✓ " : "✗ ")}{result.Message}";
                switch (result.Service)
                {
                    case "Search Console": SearchConsoleTestMessage = text; break;
                    case "Google Ads": GoogleAdsTestMessage = text; break;
                    case "Merchant Center": MerchantCenterTestMessage = text; break;
                }
            }
        }
        catch (Exception ex)
        {
            SearchConsoleTestMessage = GoogleAdsTestMessage = MerchantCenterTestMessage = $"✗ {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanDisconnect))]
    private async Task DisconnectAsync()
    {
        IsBusy = true;
        try
        {
            await _authorization.DisconnectAsync(CancellationToken.None);
            IsConnected = false;
            AccountEmail = null;
            StatusMessage = "Đã ngắt kết nối Google.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Không ngắt kết nối được: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshStatusAsync()
    {
        IsBusy = true;
        try
        {
            Apply(await _authorization.GetClientConfigurationAsync(CancellationToken.None));
            Apply(await _authorization.GetStatusAsync(CancellationToken.None));
        }
        catch (Exception ex)
        {
            IsConnected = false;
            AccountEmail = null;
            StatusMessage = $"Không kiểm tra được phiên Google: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply(GoogleConnectionStatus status)
    {
        IsConnected = status.IsConnected;
        AccountEmail = status.Account?.Email;
        StatusMessage = status.Message;
    }

    private void Apply(GoogleOAuthClientInfo? config)
    {
        ClientFileName = config?.FileName ?? "Chưa chọn tệp JSON";
        ClientProjectId = config?.ProjectId ?? string.Empty;
        ClientId = config?.ClientId ?? string.Empty;
        IsConfigured = config is not null;
    }
}
