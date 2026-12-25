using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Campaigns.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Trang "Hồ sơ thông tin": thông tin thật về việc kinh doanh để đưa vào bài viết.</summary>
public sealed partial class BusinessFactsViewModel(
    IBusinessFactService service, IWritingStyleService documents, ICampaignService campaigns, IDialogService dialogs) : ObservableObject
{
    public event EventHandler? ProfilesChanged;

    /// <summary>Mở Cài đặt ở tab đã cho.</summary>
    public Action<int>? SettingsOpener { get; set; }

    public ObservableCollection<BusinessProfileItemViewModel> Profiles { get; } = [];

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    /// <summary>Xong khi các mục của <see cref="Selected"/> đã tải.</summary>
    public Task Detail { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    [NotifyCanExecuteChangedFor(nameof(DeleteProfileCommand))]
    public partial BusinessProfileItemViewModel? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddProfileCommand))]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    [ObservableProperty]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    public partial bool ShowAiSelector { get; private set; }

    partial void OnSelectedChanged(BusinessProfileItemViewModel? value) => Detail = value?.EnsureLoadedAsync() ?? Task.CompletedTask;

    partial void OnSelectedAiModelChanged(AiModelChoice? value)
    {
        foreach (var profile in Profiles)
        {
            profile.NotifyModelChanged();
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            RefreshAiModels();
            var profiles = await service.ListAsync(CancellationToken.None);
            Selected = null;
            Profiles.Clear();
            foreach (var profile in profiles)
            {
                Profiles.Add(Item(profile));
            }

            Selected = Profiles.FirstOrDefault();
            await Detail;
            OnProfilesChanged();
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không tải được hồ sơ thông tin: {ex.Message}");
        }
    }

    public void RefreshAiModels()
    {
        var previous = SelectedAiModel;
        AiModels.Clear();
        foreach (var model in service.ListAiModels())
        {
            AiModels.Add(model);
        }

        SelectedAiModel = AiModels.FirstOrDefault(m => m == previous) ?? AiModels.FirstOrDefault(m => m.IsDefault) ?? AiModels.FirstOrDefault();
        HasAiModels = AiModels.Count > 0;
        ShowAiSelector = AiModels.Count > 1;
    }

    private bool CanAddProfile() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanAddProfile))]
    private async Task AddProfileAsync()
    {
        try
        {
            var created = await service.CreateAsync(NewName, CancellationToken.None);
            if (created.IsFailure)
            {
                dialogs.ShowError(created.Error.Message);
                return;
            }

            var item = Item(created.Value);
            Profiles.Add(item);
            Selected = item;
            NewName = string.Empty;
            OnProfilesChanged();
        }
        catch (Exception ex)
        {
            dialogs.ShowError(ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private async Task DeleteProfileAsync()
    {
        if (Selected is not { } profile)
        {
            return;
        }

        try
        {
            var used = await campaigns.CountByBusinessProfileAsync(profile.Id, CancellationToken.None);
            var warning = used == 0 ? "" : $" {used} chiến dịch đang dùng hồ sơ này sẽ không còn thông tin thật trong prompt.";
            if (!dialogs.Confirm($"Xóa hồ sơ \"{profile.Name}\" cùng {profile.FactCount} mục thông tin?{warning}"))
            {
                return;
            }

            profile.CancelWorkCommand.Execute(null);
            await service.DeleteAsync(profile.Id, CancellationToken.None);
            Profiles.Remove(profile);
            Selected = Profiles.FirstOrDefault();
            OnProfilesChanged();
        }
        catch (Exception ex)
        {
            dialogs.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void OpenSettings() => SettingsOpener?.Invoke(SettingsViewModel.AiTab);

    private void OnProfilesChanged() => ProfilesChanged?.Invoke(this, EventArgs.Empty);

    private BusinessProfileItemViewModel Item(BusinessProfileDto profile) =>
        new(service, documents, dialogs, profile, () => SelectedAiModel, OnProfilesChanged);
}
