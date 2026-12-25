using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class AiSettingsViewModel : ObservableObject
{
    private readonly IAiSettingsService _settings;
    private readonly IDialogService _dialogs;

    public AiSettingsViewModel(IAiSettingsService settings, IDialogService dialogs)
    {
        _settings = settings;
        _dialogs = dialogs;
        foreach (var dto in settings.GetProviders())
        {
            Track(new AiProviderItemViewModel(dto));
        }

        Selected = Providers.FirstOrDefault();
    }

    public ObservableCollection<AiProviderItemViewModel> Providers { get; } = [];

    public IReadOnlyList<KeyValuePair<AiProviderKind, string>> KindOptions => DisplayNames.AiKindOptions;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand), nameof(SetDefaultCommand), nameof(TestCommand))]
    public partial AiProviderItemViewModel? Selected { get; set; }

    [ObservableProperty]
    public partial string? StatusMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsStatusError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestCommand), nameof(SaveCommand))]
    public partial bool IsBusy { get; private set; }

    [RelayCommand]
    private void Add()
    {
        var number = 1;
        while (Providers.Any(p => string.Equals(p.Name.Trim(), $"AI mới {number}", StringComparison.OrdinalIgnoreCase)))
        {
            number++;
        }

        var item = new AiProviderItemViewModel(new AiProviderDto(
            $"AI mới {number}", AiProviderKind.Gemini, string.Empty, string.Empty, string.Empty, Enabled: true,
            IsDefault: !Providers.Any(p => p.IsDefault)));
        Track(item);
        Selected = item;
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Remove()
    {
        var item = Selected!;
        var index = Providers.IndexOf(item);
        item.PropertyChanged -= OnItemChanged;
        Providers.Remove(item);
        if (item.IsDefault)
        {
            MoveDefaultToFirstEnabled();
        }

        Selected = Providers.Count == 0 ? null : Providers[Math.Min(index, Providers.Count - 1)];
    }

    private bool CanSetDefault() => Selected is { Enabled: true, IsDefault: false };

    [RelayCommand(CanExecute = nameof(CanSetDefault))]
    private void SetDefault()
    {
        foreach (var p in Providers)
        {
            p.IsDefault = p == Selected;
        }
    }

    private bool CanTest() => Selected is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestAsync()
    {
        var item = Selected!;
        IsBusy = true;
        IsStatusError = false;
        StatusMessage = "Đang kiểm tra…";
        try
        {
            var result = await _settings.TestAsync(item.ToDto(), CancellationToken.None);
            if (result.IsFailure)
            {
                SetError("Không kiểm tra được: " + result.Error.Message);
                return;
            }

            item.ModelSuggestions.Clear();
            foreach (var model in result.Value)
            {
                item.ModelSuggestions.Add(model);
            }

            StatusMessage = $"Kết nối thành công: {result.Value.Count} model.";
        }
        catch (Exception ex)
        {
            SetError($"Không kiểm tra được: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool NotBusy() => !IsBusy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private void Save()
    {
        var result = _settings.Save([.. Providers.Select(p => p.ToDto())]);
        IsStatusError = result.IsFailure;
        var message = result.IsSuccess ? "Đã lưu." : result.Error.Message;
        StatusMessage = message;
        if (result.IsFailure)
        {
            _dialogs.ShowError(message);
        }
    }

    private void SetError(string message)
    {
        IsStatusError = true;
        StatusMessage = message;
        _dialogs.ShowError(message);
    }

    private void Track(AiProviderItemViewModel item)
    {
        item.PropertyChanged += OnItemChanged;
        Providers.Add(item);
    }

    // A disabled entry cannot stay default: hand the default to the first enabled entry.
    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        var item = (AiProviderItemViewModel)sender!;
        if (e.PropertyName == nameof(AiProviderItemViewModel.Enabled) && !item.Enabled && item.IsDefault)
        {
            item.IsDefault = false;
            MoveDefaultToFirstEnabled();
        }

        if (e.PropertyName is nameof(AiProviderItemViewModel.Enabled) or nameof(AiProviderItemViewModel.IsDefault))
        {
            SetDefaultCommand.NotifyCanExecuteChanged();
        }
    }

    private void MoveDefaultToFirstEnabled()
    {
        if (!Providers.Any(p => p.IsDefault) && Providers.FirstOrDefault(p => p.Enabled) is { } next)
        {
            next.IsDefault = true;
        }
    }
}
