using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.GoogleServices.Application;
using ContentFactory.Shell.Wpf.Services;
using System.Collections.ObjectModel;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class GoogleServicesSettingsViewModel : ObservableObject
{
    private readonly IGoogleAuthorizationService _authorization;
    private readonly IDialogService _dialogs;

    public GoogleServicesSettingsViewModel(IGoogleAuthorizationService authorization, IDialogService dialogs)
    {
        _authorization = authorization;
        _dialogs = dialogs;
        _ = RefreshStatusAsync();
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
    [NotifyCanExecuteChangedFor(nameof(GetKeywordIdeasCommand))]
    public partial string KeywordCustomerId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeywordLoginCustomerId { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeywordSeeds { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeywordUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeywordLanguageId { get; set; } = "1040";

    [ObservableProperty]
    public partial string KeywordGeoTargetId { get; set; } = "2704";

    [ObservableProperty]
    public partial string KeywordIdeasMessage { get; private set; } = "Nhập từ khóa gốc hoặc URL để bắt đầu.";

    public ObservableCollection<GoogleKeywordIdea> KeywordIdeas { get; } = [];

    [ObservableProperty]
    public partial string SearchConsoleTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    public partial string GoogleAdsTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    public partial string MerchantCenterTestMessage { get; private set; } = "Chưa kiểm tra.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(LoadClientConfigurationCommand), nameof(TestServicesCommand), nameof(GetKeywordIdeasCommand))]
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
        try
        {
            var status = await _authorization.ConnectAsync(CancellationToken.None);
            Apply(status);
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

    private bool CanGetKeywordIdeas() => !IsBusy && IsConnected && !string.IsNullOrWhiteSpace(KeywordCustomerId);

    [RelayCommand(CanExecute = nameof(CanGetKeywordIdeas))]
    private async Task GetKeywordIdeasAsync()
    {
        IsBusy = true;
        KeywordIdeas.Clear();
        KeywordIdeasMessage = "Đang lấy gợi ý từ Google Ads…";
        try
        {
            var keywords = KeywordSeeds.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(keyword => !string.IsNullOrWhiteSpace(keyword)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var request = new GoogleKeywordIdeaRequest(
                KeywordCustomerId,
                keywords,
                string.IsNullOrWhiteSpace(KeywordUrl) ? null : KeywordUrl,
                KeywordLanguageId,
                KeywordGeoTargetId,
                string.IsNullOrWhiteSpace(KeywordLoginCustomerId) ? null : KeywordLoginCustomerId);
            var ideas = await _authorization.GetKeywordIdeasAsync(request, CancellationToken.None);
            foreach (var idea in ideas)
            {
                KeywordIdeas.Add(idea);
            }

            KeywordIdeasMessage = ideas.Count == 0 ? "Google Ads không trả về gợi ý nào." : $"Nhận được {ideas.Count} gợi ý từ khóa.";
        }
        catch (Exception ex)
        {
            KeywordIdeasMessage = $"Không lấy được gợi ý: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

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
