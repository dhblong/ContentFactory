using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.GoogleServices.Application;
using ContentFactory.Settings.Infrastructure;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class GoogleServicesSettingsViewModel : ObservableObject
{
    private const string SettingsSection = "GoogleServices";
    private const string ClientIdKey = "ClientId";
    private readonly IGoogleAuthorizationService _authorization;
    private readonly XmlSettingsFile _settingsFile;

    public GoogleServicesSettingsViewModel(IGoogleAuthorizationService authorization, XmlSettingsFile settingsFile)
    {
        _authorization = authorization;
        _settingsFile = settingsFile;
        ClientId = settingsFile.Values.GetValueOrDefault($"{SettingsSection}:{ClientIdKey}") ?? string.Empty;
        _ = RefreshStatusAsync();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(SaveClientIdCommand))]
    public partial string ClientId { get; set; }

    [ObservableProperty]
    public partial string StatusMessage { get; private set; } = "Đang kiểm tra phiên Google…";

    [ObservableProperty]
    public partial string? AccountEmail { get; private set; }

    [ObservableProperty]
    public partial bool IsConnected { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DisconnectCommand), nameof(SaveClientIdCommand))]
    public partial bool IsBusy { get; private set; }

    private bool CanSaveClientId() => !IsBusy && !string.IsNullOrWhiteSpace(ClientId);

    [RelayCommand(CanExecute = nameof(CanSaveClientId))]
    private void SaveClientId()
    {
        StatusMessage = PersistClientId() ? "Đã lưu OAuth Client ID." : StatusMessage;
    }

    private bool CanConnect() => !IsBusy && !string.IsNullOrWhiteSpace(ClientId);

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(ClientId))
        {
            StatusMessage = "Nhập OAuth Client ID trước khi kết nối.";
            return;
        }

        IsBusy = true;
        StatusMessage = "Đang mở trình duyệt để xác thực với Google…";
        try
        {
            if (!PersistClientId())
            {
                return;
            }

            var status = await _authorization.ConnectAsync(ClientId.Trim(), CancellationToken.None);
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
            Apply(await _authorization.GetStatusAsync(ClientId.Trim(), CancellationToken.None));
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

    private bool PersistClientId()
    {
        var saved = _settingsFile.SaveSection(SettingsSection, new Dictionary<string, string>
        {
            [ClientIdKey] = ClientId.Trim(),
        });
        if (saved.IsFailure)
        {
            StatusMessage = saved.Error.Message;
            return false;
        }

        return true;
    }
}
