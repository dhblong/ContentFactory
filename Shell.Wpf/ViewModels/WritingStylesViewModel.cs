using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Trang "Bài viết mẫu": danh sách văn phong; mỗi văn phong tự giữ phần đang soạn nên chuyển qua lại không mất chữ.</summary>
public sealed partial class WritingStylesViewModel(IWritingStyleService service, IDialogService dialogs, IArticleReviewService reviews) : ObservableObject
{
    public event EventHandler? StylesChanged;

    /// <summary>Mở Cài đặt ở tab đã cho.</summary>
    public Action<int>? SettingsOpener { get; set; }

    public ObservableCollection<WritingStyleItemViewModel> Styles { get; } = [];

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    /// <summary>Xong khi bài mẫu của <see cref="Selected"/> đã tải.</summary>
    public Task Detail { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    [NotifyCanExecuteChangedFor(nameof(DeleteStyleCommand))]
    public partial WritingStyleItemViewModel? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddStyleCommand))]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    [ObservableProperty]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    public partial bool ShowAiSelector { get; private set; }

    partial void OnSelectedChanged(WritingStyleItemViewModel? value) => Detail = value?.EnsureLoadedAsync() ?? Task.CompletedTask;

    partial void OnSelectedAiModelChanged(AiModelChoice? value)
    {
        foreach (var style in Styles)
        {
            style.AnalyzeCommand.NotifyCanExecuteChanged();
            style.SuggestCommand.NotifyCanExecuteChanged();
            style.ScoreSamplesCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            RefreshAiModels();
            var styles = await service.ListAsync(CancellationToken.None);
            Selected = null;
            Styles.Clear();
            foreach (var style in styles)
            {
                Styles.Add(Item(style));
            }

            Selected = Styles.FirstOrDefault();
            await Detail;
            StylesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không tải được văn phong: {ex.Message}");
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

    private bool CanAddStyle() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanAddStyle))]
    private async Task AddStyleAsync()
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
            Styles.Add(item);
            Selected = item;
            NewName = string.Empty;
            StylesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            dialogs.ShowError(ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private async Task DeleteStyleAsync()
    {
        if (Selected is not { } style
            || !dialogs.Confirm($"Xóa văn phong \"{style.Name}\" cùng {style.Samples.Count} bài mẫu? Chiến dịch đang dùng văn phong này sẽ phải chọn lại."))
        {
            return;
        }

        try
        {
            style.CancelAnalyzeCommand.Execute(null);
            await service.DeleteAsync(style.Id, CancellationToken.None);
            Styles.Remove(style);
            Selected = Styles.FirstOrDefault();
            StylesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            dialogs.ShowError(ex.Message);
        }
    }

    [RelayCommand]
    private void OpenSettings() => SettingsOpener?.Invoke(SettingsViewModel.AiTab);

    private WritingStyleItemViewModel Item(WritingStyleDto style) =>
        new(service, dialogs, reviews, style, () => SelectedAiModel, () => StylesChanged?.Invoke(this, EventArgs.Empty));
}
