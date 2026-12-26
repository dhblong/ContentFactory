using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class CampaignListViewModel : ObservableObject
{
    private readonly ICampaignService _service;
    private readonly IDialogService _dialogs;
    private readonly IArticleWritingService _writing;
    private bool _suppressEditorLoad;
    private int _loadVersion;

    public CampaignListViewModel(ICampaignService service, CampaignEditorViewModel editor, IDialogService dialogs, IArticleWritingService writing)
    {
        _writing = writing;
        _service = service;
        _dialogs = dialogs;
        Editor = editor;
        Editor.Saved += (_, id) => RefreshAfterSaveCommand.Execute(id);
        Editor.ChangedElsewhere += (_, _) => LoadCommand.Execute(null);
    }

    public CampaignEditorViewModel Editor { get; }

    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    // Ignore case and accents so "den" finds "Đèn": many users type Vietnamese without diacritics.
    private const CompareOptions SearchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    public ObservableCollection<CampaignSummaryDto> Items { get; } = [];

    /// <summary>Items that pass the search text and state filter; what the list shows.</summary>
    public ObservableCollection<CampaignSummaryDto> VisibleItems { get; } = [];

    public IReadOnlyList<KeyValuePair<CampaignState?, string>> StateFilterOptions { get; } =
    [
        new(null, "Tất cả trạng thái"),
        .. Enum.GetValues<CampaignState>().Select(s => new KeyValuePair<CampaignState?, string>(s, DisplayNames.Of(s))),
    ];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CampaignState? StateFilter { get; set; }

    /// <summary>Ẩn danh sách để phần chiến dịch rộng hơn.</summary>
    [ObservableProperty]
    public partial bool IsListHidden { get; private set; }

    [RelayCommand]
    private void ToggleList() => IsListHidden = !IsListHidden;

    public bool HasAnyCampaign => Items.Count > 0;

    /// <summary>Campaigns exist but none passes the filter.</summary>
    public bool HasNoMatch => Items.Count > 0 && VisibleItems.Count == 0;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnStateFilterChanged(CampaignState? value) => ApplyFilter();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial CampaignSummaryDto? SelectedItem { get; set; }

    partial void OnSelectedItemChanged(CampaignSummaryDto? value)
    {
        if (!_suppressEditorLoad)
        {
            LoadSelectedCommand.Execute(value);
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        // Only the latest load may fill the list: an older one finishing later would bring back stale rows.
        var version = ++_loadVersion;
        var selectedId = SelectedItem?.Id;
        var items = await _service.ListAsync(CancellationToken.None);
        if (version != _loadVersion)
        {
            return;
        }

        _suppressEditorLoad = true;
        try
        {
            Items.Clear();
            foreach (var item in items)
            {
                Items.Add(item);
            }

            SelectedItem = Items.FirstOrDefault(i => i.Id == selectedId);
        }
        finally
        {
            _suppressEditorLoad = false;
        }

        ApplyFilter();
    }

    /// <summary>Reloads the list and opens the given campaign, clearing search and filter so it is visible.</summary>
    public async Task OpenAsync(Guid id)
    {
        if (!MayLeave(id))
        {
            return;
        }

        SearchText = string.Empty;
        StateFilter = null;
        await LoadAsync();
        _suppressEditorLoad = true;
        SelectedItem = Items.FirstOrDefault(i => i.Id == id);
        _suppressEditorLoad = false;
        await Editor.LoadAsync(id);
    }

    /// <summary>Tạo chiến dịch nháp mang tên nhóm từ khóa rồi mở ngay tab Bài viết.</summary>
    /// <returns>False khi người dùng dừng lại hoặc không tạo được.</returns>
    public async Task<bool> CreateFromGroupAsync(string groupName)
    {
        if (!MayLeave(null)
            || (Items.Any(i => string.Equals(i.Name, groupName, StringComparison.OrdinalIgnoreCase))
                && !_dialogs.Confirm($"Đã có chiến dịch \"{groupName}\". Tạo thêm một chiến dịch cùng tên?")))
        {
            return false;
        }

        var setup = new CampaignSetupViewModel(groupName, Editor.StyleOptions, Editor.ProfileOptions);
        if (setup.HasChoices && !_dialogs.AskCampaignSetup(setup))
        {
            return false;
        }

        var details = new CampaignDetailsInput(groupName, null, CampaignContentType.Seo, "vi", null, 1, setup.Style.Id, setup.Profile.Id);
        var created = await _service.CreateAsync(details, CancellationToken.None);
        if (created.IsFailure)
        {
            _dialogs.ShowError(created.Error.Message);
            return false;
        }

        Editor.Plan.Reset();
        await OpenAsync(created.Value.Id);
        Editor.SelectedTab = CampaignEditorViewModel.ArticlesTab;
        await Editor.TabLoad;
        return true;
    }

    /// <summary>Kết quả chia bài tốn tiền AI nên phải hỏi trước khi mở chiến dịch khác.</summary>
    private bool MayLeave(Guid? next) =>
        Editor.CampaignId == next
        || ((!Editor.Plan.HasUnsavedWork || _dialogs.Confirm("Bỏ kết quả chia bài chưa lưu của chiến dịch đang mở?"))
            && (!Editor.Written.HasUnsavedEdit || _dialogs.Confirm("Bỏ phần bài viết đang sửa chưa lưu?")));

    /// <summary>Closes the open campaign and clears the selection, so picking it again reloads it.</summary>
    public void CloseCampaign()
    {
        _suppressEditorLoad = true;
        SelectedItem = null;
        _suppressEditorLoad = false;
        Editor.Close();
    }

    // "Đ/đ" is a letter of its own, not a base letter plus a mark, so IgnoreNonSpace does not fold it.
    private static string Fold(string text) => text.Replace('Đ', 'D').Replace('đ', 'd');

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        var selected = SelectedItem;
        _suppressEditorLoad = true;
        try
        {
            VisibleItems.Clear();
            foreach (var item in Items.Where(i =>
                         (StateFilter is not { } state || i.State == state) &&
                         (search.Length == 0 || Compare.IndexOf(Fold(i.Name), Fold(search), SearchOptions) >= 0)))
            {
                VisibleItems.Add(item);
            }

            // The list control drops its selection while its items are rebuilt; put it back.
            SelectedItem = selected;
        }
        finally
        {
            _suppressEditorLoad = false;
        }

        DeleteCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasAnyCampaign));
        OnPropertyChanged(nameof(HasNoMatch));
    }

    /// <summary>The "Tải lại" button: refreshes the list and the open campaign.</summary>
    [RelayCommand]
    private async Task ReloadAsync()
    {
        await LoadAsync();
        if (Editor.CampaignId is not { } id)
        {
            return;
        }

        if (Editor.IsDirty && !_dialogs.Confirm("Bỏ các thay đổi chưa lưu và tải lại chiến dịch?"))
        {
            return;
        }

        await Editor.LoadAsync(id);
    }

    [RelayCommand]
    private async Task LoadSelectedAsync(CampaignSummaryDto? item)
    {
        if (item is null)
        {
            return;
        }

        if (!MayLeave(item.Id))
        {
            _suppressEditorLoad = true;
            SelectedItem = Items.FirstOrDefault(i => i.Id == Editor.CampaignId);
            _suppressEditorLoad = false;
            return;
        }

        await Editor.LoadAsync(item.Id);
    }

    [RelayCommand]
    private void New()
    {
        if (!MayLeave(null))
        {
            return;
        }

        _suppressEditorLoad = true;
        SelectedItem = null;
        _suppressEditorLoad = false;
        Editor.StartNew();
    }

    [RelayCommand]
    private async Task RefreshAfterSaveAsync(Guid savedId)
    {
        await LoadAsync();
        _suppressEditorLoad = true;
        SelectedItem = Items.FirstOrDefault(i => i.Id == savedId);
        _suppressEditorLoad = false;
    }

    // Only a campaign the user can see in the list: the filter may hide the selected one.
    private bool CanDelete() =>
        SelectedItem is { State: CampaignState.Draft or CampaignState.Cancelled } item && VisibleItems.Contains(item);

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var item = SelectedItem!;
        var written = await _writing.CountWrittenAsync(item.Id, null, CancellationToken.None);
        if (!_dialogs.Confirm(written == 0 ? $"Xóa chiến dịch \"{item.Name}\"?" : $"Xóa chiến dịch \"{item.Name}\" cùng {written} bài đã viết?"))
        {
            return;
        }

        if (Editor.Written.IsWriting(item.Id))
        {
            await Editor.Written.StopAndWaitAsync();
        }

        var result = await _service.DeleteAsync(item.Id, CancellationToken.None);
        if (result.IsFailure)
        {
            _dialogs.ShowError(result.Error.Message);
            return;
        }

        await _writing.DeleteAsync(item.Id, null, CancellationToken.None);
        Editor.Close();
        _suppressEditorLoad = true;
        SelectedItem = null;
        _suppressEditorLoad = false;
        await LoadAsync();
    }
}
