using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class DatabaseSettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;

    public DatabaseSettingsViewModel(ISettingsService settings)
    {
        _settings = settings;
        var stored = settings.GetDatabase();
        Server = stored.Server;
        Port = stored.Port.ToString(CultureInfo.InvariantCulture);
        Database = stored.Database;
        UserName = stored.UserName;
        Password = stored.Password;
        FileProblem = settings.FileProblem;
    }

    /// <summary>Raised after a successful save.</summary>
    public event EventHandler? Saved;

    [ObservableProperty]
    public partial string Server { get; set; }

    /// <summary>Text, so a half-typed or invalid port is reported instead of silently kept.</summary>
    [ObservableProperty]
    public partial string Port { get; set; }

    [ObservableProperty]
    public partial string Database { get; set; }

    [ObservableProperty]
    public partial string UserName { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; }

    [ObservableProperty]
    public partial bool ShowPassword { get; set; }

    public string? FileProblem { get; }

    [ObservableProperty]
    public partial string? StatusMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsStatusError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand), nameof(SaveCommand))]
    public partial bool IsBusy { get; private set; }

    private bool CanRun() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task TestAsync()
    {
        if (Input() is not { } input)
        {
            return;
        }

        IsBusy = true;
        StatusMessage = "Đang kiểm tra kết nối…";
        IsStatusError = false;
        try
        {
            var result = await _settings.TestDatabaseAsync(input, CancellationToken.None);
            Report(result, "Kết nối thành công.", "Không kết nối được: ");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void Save()
    {
        if (Input() is not { } input)
        {
            return;
        }

        var result = _settings.SaveDatabase(input);
        Report(result, "Đã lưu.", string.Empty);
        if (result.IsSuccess)
        {
            Saved?.Invoke(this, EventArgs.Empty);
        }
    }

    private DatabaseSettingsDto? Input()
    {
        if (!int.TryParse(Port.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            StatusMessage = "Cổng phải là số.";
            IsStatusError = true;
            return null;
        }

        return new DatabaseSettingsDto(Server, port, Database, UserName, Password);
    }

    private void Report(Result result, string success, string failurePrefix)
    {
        IsStatusError = result.IsFailure;
        StatusMessage = result.IsSuccess ? success : failurePrefix + result.Error.Message;
    }
}
