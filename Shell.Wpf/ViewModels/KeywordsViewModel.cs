using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>
/// Trang "Từ khóa" (Split Pane): danh sách bên trái có tìm kiếm, lọc nhóm, lọc lượng tìm kiếm và thao tác hàng loạt;
/// bên phải là chi tiết một từ khóa với nhóm và LSI.
/// </summary>
public sealed partial class KeywordsViewModel : ObservableObject
{
    private readonly IKeywordService _service;
    private readonly IDialogService _dialogs;
    private readonly Dictionary<int, KeywordGroupDto> _groups = [];
    private IReadOnlyList<KeywordRowViewModel> _selectedRows = [];
    private CancellationTokenSource? _refresh;

    public KeywordsViewModel(IKeywordService service, IDialogService dialogs)
    {
        _service = service;
        _dialogs = dialogs;
        GroupFilters.Add(AllGroups);
        SelectedGroup = AllGroups;
        Grouping = new KeywordGroupingViewModel(service, new GroupingHost(
            () => VisibleRows,
            () => Rows.Select(r => r.Id).ToHashSet(),
            () => [.. GroupFilters.Where(g => g.Group is not null).Select(g => g.Group!.Name)],
            () => SelectedAiModel,
            ReloadAfterGroupingAsync));
        Import = new KeywordImportViewModel(service, dialogs);
        Import.Imported += (_, result) => Reloading = OnImportedAsync(result);
        Import.SettingsOpener = tab => SettingsOpener?.Invoke(tab);
    }

    private static GroupFilterItem AllGroups { get; } = new(null, "Tất cả nhóm");

    /// <summary>Mở Cài đặt ở tab đã cho; do MainViewModel gán.</summary>
    public Action<int>? SettingsOpener { get; set; }

    /// <summary>Tạo chiến dịch từ tên nhóm và chuyển sang trang Chiến dịch; do MainViewModel gán.</summary>
    public Func<string, Task>? CampaignCreator { get; set; }

    private bool CanCreateCampaign() => SelectedGroup?.Group is not null;

    [RelayCommand(CanExecute = nameof(CanCreateCampaign))]
    private async Task CreateCampaignAsync()
    {
        if (SelectedGroup?.Group is { } group && CampaignCreator is { } create)
        {
            await create(group.Name);
        }
    }

    /// <summary>Khung "Gom nhóm bằng AI".</summary>
    public KeywordGroupingViewModel Grouping { get; }

    private Task ReloadAfterGroupingAsync(string? notice) => RunAsync(async () =>
    {
        await ReloadAsync();
        Notice = notice;
    });

    /// <summary>Hai khung Lọc và Gom nhóm dùng chung một chỗ: mở khung này thì đóng khung kia.</summary>
    [RelayCommand]
    private void ToggleGrouping()
    {
        Grouping.IsOpen = !Grouping.IsOpen;
        IsFilterOpen = IsFilterOpen && !Grouping.IsOpen;
    }

    partial void OnSelectedAiModelChanged(AiModelChoice? value) => Grouping?.UpdateScope();

    /// <summary>Panel "Thêm từ khóa"; giữ suốt phiên để nhớ ô nhập và bản xem trước của từng tab.</summary>
    public KeywordImportViewModel Import { get; }

    /// <summary>Xong khi danh sách đã tải lại sau lần lưu gần nhất của panel.</summary>
    public Task Reloading { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial KeywordRowViewModel? ScrollTarget { get; private set; }

    public ObservableCollection<KeywordRowViewModel> Rows { get; } = [];

    public ObservableCollection<KeywordRowViewModel> VisibleRows { get; } = [];

    public ObservableCollection<GroupFilterItem> GroupFilters { get; } = [];

    public ObservableCollection<GroupEditItem> GroupEditors { get; } = [];

    public ObservableCollection<LsiDto> Lsi { get; } = [];

    public ObservableCollection<KeywordGroupDto> SelectedGroups { get; } = [];

    public ObservableCollection<LsiCandidateViewModel> LsiCandidates { get; } = [];

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    /// <summary>Xong khi phần chi tiết của <see cref="Selected"/> đã tải.</summary>
    public Task Detail { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCampaignCommand))]
    public partial GroupFilterItem SelectedGroup { get; set; }

    [ObservableProperty]
    public partial string MinVolumeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SummaryText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    public partial bool HasRows { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    [NotifyCanExecuteChangedFor(nameof(RefreshVisibleMetricsCommand))]
    public partial bool HasVisibleRows { get; private set; }

    public string EmptyText => HasRows ? "Không có từ khóa khớp" : "Kho từ khóa đang trống.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AssignCommand), nameof(UnassignCommand), nameof(RefreshMetricsCommand), nameof(DeleteCommand))]
    public partial bool HasSelection { get; private set; }

    [ObservableProperty]
    public partial string SelectionText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AssignGroupName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AssignCommand), nameof(UnassignCommand), nameof(RefreshMetricsCommand), nameof(DeleteCommand), nameof(LoadCommand), nameof(RefreshVisibleMetricsCommand), nameof(FilterKeywordsCommand), nameof(ClearFilterResultsCommand))]
    public partial bool IsRefreshing { get; private set; }

    [ObservableProperty]
    public partial string RefreshProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateLsiCommand), nameof(AddManualLsiCommand), nameof(AddGroupToSelectedCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    public partial KeywordRowViewModel? Selected { get; set; }

    public bool HasSelected => Selected is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateLsiCommand))]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    [ObservableProperty]
    public partial bool ShowAiSelector { get; private set; }

    [ObservableProperty]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GenerateLsiCommand))]
    public partial bool IsGenerating { get; private set; }

    [ObservableProperty]
    public partial bool HasLsiCandidates { get; private set; }

    [ObservableProperty]
    public partial string ManualLsiText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewGroupName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsManagingGroups { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; private set; }

    public bool HasError => ErrorMessage is not null;

    /// <summary>Tab Cài đặt liên quan tới lỗi đang hiện; null thì không hiện nút "Mở Cài đặt".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorSettingsLink))]
    public partial int? ErrorSettingsTab { get; private set; }

    public bool HasErrorSettingsLink => ErrorSettingsTab is not null;

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedGroupChanged(GroupFilterItem value) => ApplyFilter();

    partial void OnMinVolumeTextChanged(string value) => ApplyFilter();

    partial void OnSelectedChanged(KeywordRowViewModel? value)
    {
        LsiCandidates.Clear();
        HasLsiCandidates = false;
        ManualLsiText = string.Empty;
        Detail = LoadDetailAsync(value);
        UpdateSelectionSummary();
    }

    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadAsync()
    {
        try
        {
            await ReloadAsync();
        }
        catch (Exception ex)
        {
            ShowError($"Không tải được kho từ khóa: {ex.Message}", null);
        }
    }

    private bool CanLoad() => !IsRefreshing;

    /// <summary>Tải lại danh sách và tô sáng các từ vừa thêm.</summary>
    public async Task ReloadAndHighlightAsync(IReadOnlyCollection<long> ids)
    {
        await LoadAsync();
        foreach (var row in Rows)
        {
            row.IsHighlighted = ids.Contains(row.Id);
        }
    }

    [RelayCommand]
    private Task OpenImportAsync() => Import.OpenAsync();

    private async Task OnImportedAsync(ImportResult result)
    {
        await ReloadAndHighlightAsync(result.AddedIds);
        ScrollTarget = VisibleRows.FirstOrDefault(r => r.IsHighlighted);
        Notice = result.Skipped > 0
            ? $"Đã thêm {result.Added} từ khóa · bỏ qua {result.Skipped} từ đã có."
            : $"Đã thêm {result.Added} từ khóa.";
    }

    public void SetSelectedRows(IReadOnlyList<KeywordRowViewModel> rows)
    {
        var selected = rows.ToHashSet();
        foreach (var row in Rows)
        {
            row.IsBulkSelected = selected.Contains(row);
        }

        _selectedRows = [.. rows];
        UpdateSelectionSummary();
    }

    private IReadOnlyList<KeywordRowViewModel> ActionSelection =>
        _selectedRows.Count > 0 ? _selectedRows : Selected is { } row ? [row] : [];

    private void UpdateSelectionSummary()
    {
        var rows = ActionSelection;
        HasSelection = rows.Count > 0;
        SelectionText = rows.Count > 0 ? $"Đã chọn {rows.Count} từ khóa" : string.Empty;
    }

    private bool CanChangeSelection() => HasSelection && !IsRefreshing;

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private async Task AssignAsync()
    {
        var name = AssignGroupName.Trim();
        if (name.Length == 0)
        {
            ShowError("Nhập tên nhóm để gán.", null);
            return;
        }

        await RunAsync(async () =>
        {
            await _service.AssignAsync(SelectedIds(), name, CancellationToken.None);
            AssignGroupName = string.Empty;
            await ReloadAsync();
            Notice = $"Đã gán nhóm \"{name}\".";
        });
    }

    private bool CanUnassign() => CanChangeSelection() && SelectedGroup.Group is not null;

    /// <summary>Bỏ các dòng đã chọn khỏi nhóm đang lọc.</summary>
    [RelayCommand(CanExecute = nameof(CanUnassign))]
    private Task UnassignAsync() => SelectedGroup.Group is not { } group
        ? Task.CompletedTask
        : RunAsync(async () =>
        {
            await _service.UnassignAsync(SelectedIds(), group.Id, CancellationToken.None);
            await ReloadAsync();
            Notice = $"Đã bỏ khỏi nhóm \"{group.Name}\".";
        });

    /// <summary>Thanh thao tác: tra lại số liệu các dòng đã chọn, kể cả từ vừa cập nhật.</summary>
    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private Task RefreshMetricsAsync()
    {
        var ids = SelectedIds();
        return RunRefreshAsync(ids.Count, async (progress, ct) =>
        {
            await _service.RefreshMetricsAsync(ids, new Progress<int>(done => progress(done, ids.Count)), ct);
            return $"Đã cập nhật số liệu {ids.Count} từ khóa.";
        });
    }

    private bool CanRefreshVisible() => HasVisibleRows && !IsRefreshing;

    /// <summary>
    /// Thanh công cụ: cập nhật mọi dòng đang hiện theo bộ lọc, nhưng chỉ gửi Google những từ chưa có số liệu
    /// hoặc đã cũ, để đỡ tốn hạn mức Google Ads.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRefreshVisible))]
    private Task RefreshVisibleMetricsAsync()
    {
        List<long> ids = [.. VisibleRows.Select(r => r.Id)];
        return RunRefreshAsync(ids.Count, async (progress, ct) =>
        {
            var result = await _service.RefreshStaleMetricsAsync(ids, new Progress<RefreshProgress>(p => progress(p.Done, p.Total)), ct);
            var vi = KeywordRowViewModel.Vietnamese;
            var days = (int)KeywordService.MetricsMaxAge.TotalDays;
            return (result.Refreshed, result.Skipped) switch
            {
                (0, _) => $"Các từ khóa đang hiện đều đã cập nhật trong {days} ngày qua, không cần tra lại.",
                (var done, 0) => string.Create(vi, $"Đã cập nhật số liệu {done:N0} từ khóa."),
                var (done, skipped) => string.Create(vi, $"Đã cập nhật số liệu {done:N0} từ khóa · bỏ qua {skipped:N0} từ đã cập nhật trong {days} ngày qua."),
            };
        });
    }

    private async Task RunRefreshAsync(int total, Func<Action<int, int>, CancellationToken, Task<string>> refresh)
    {
        using var cancel = new CancellationTokenSource();
        _refresh = cancel;
        IsRefreshing = true;
        RefreshProgressText = string.Create(KeywordRowViewModel.Vietnamese, $"Đang cập nhật 0/{total:N0}…");
        ClearMessages();
        try
        {
            Notice = await refresh(
                (done, count) => RefreshProgressText = string.Create(KeywordRowViewModel.Vietnamese, $"Đang cập nhật {done:N0}/{count:N0}…"),
                cancel.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Notice = "Đã hủy cập nhật số liệu.";
        }
        catch (KeywordSourceException ex)
        {
            ShowError(ex.Message, SettingsViewModel.GoogleServicesTab);
        }
        catch (Exception ex)
        {
            ShowError($"Không cập nhật được số liệu: {ex.Message}", null);
        }
        finally
        {
            _refresh = null;
            IsRefreshing = false;
            RefreshProgressText = string.Empty;
        }

        // Các lô đã xong vẫn được lưu, kể cả khi bị hủy hay lỗi giữa chừng.
        await LoadAsync();
    }

    [RelayCommand]
    private void CancelRefresh() => _refresh?.Cancel();

    [RelayCommand(CanExecute = nameof(CanChangeSelection))]
    private async Task DeleteAsync()
    {
        var rows = ActionSelection;
        var lsi = rows.Sum(r => r.LsiCount);
        var message = lsi > 0
            ? $"Xóa {rows.Count} từ khóa đã chọn và toàn bộ {lsi} LSI đi kèm?"
            : $"Xóa {rows.Count} từ khóa đã chọn?";
        if (!_dialogs.Confirm(message))
        {
            return;
        }

        await RunAsync(async () =>
        {
            var removedLsi = await _service.DeleteAsync([.. rows.Select(row => row.Id)], CancellationToken.None);
            SetSelectedRows([]);
            await ReloadAsync();
            Notice = removedLsi > 0
                ? $"Đã xóa {rows.Count} từ khóa cùng {removedLsi} LSI đi kèm."
                : $"Đã xóa {rows.Count} từ khóa.";
        });
    }

    private bool CanEditSelected() => Selected is not null;

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task AddGroupToSelectedAsync()
    {
        var name = NewGroupName.Trim();
        if (Selected is not { } row || name.Length == 0)
        {
            return;
        }

        await RunAsync(async () =>
        {
            await _service.AssignAsync([row.Id], name, CancellationToken.None);
            NewGroupName = string.Empty;
            await ReloadAsync();
            ShowGroupsOf(row);
        });
    }

    [RelayCommand]
    private Task RemoveGroupFromSelectedAsync(KeywordGroupDto? group) => Selected is not { } row || group is null
        ? Task.CompletedTask
        : RunAsync(async () =>
        {
            await _service.UnassignAsync([row.Id], group.Id, CancellationToken.None);
            await ReloadAsync();
            ShowGroupsOf(row);
        });

    [RelayCommand]
    private void ToggleGroupManager() => IsManagingGroups = !IsManagingGroups;

    [RelayCommand]
    private Task RenameGroupAsync(GroupEditItem? item)
    {
        var name = item?.Name.Trim() ?? string.Empty;
        return item is null || name.Length == 0 || name == item.Group.Name
            ? Task.CompletedTask
            : RunAsync(async () =>
            {
                await _service.RenameGroupAsync(item.Group.Id, name, CancellationToken.None);
                await ReloadAsync();
                Notice = $"Đã đổi tên nhóm thành \"{name}\".";
            });
    }

    [RelayCommand]
    private async Task DeleteGroupAsync(KeywordGroupDto? group)
    {
        if (group is null || !_dialogs.Confirm($"Xóa nhóm \"{group.Name}\"? Từ khóa không bị xóa."))
        {
            return;
        }

        await RunAsync(async () =>
        {
            await _service.DeleteGroupAsync(group.Id, CancellationToken.None);
            await ReloadAsync();
            Notice = $"Đã xóa nhóm \"{group.Name}\".";
        });
    }

    private bool CanGenerateLsi() => Selected is not null && SelectedAiModel is not null && !IsGenerating;

    [RelayCommand(CanExecute = nameof(CanGenerateLsi))]
    private async Task GenerateLsiAsync()
    {
        if (Selected is not { } row || SelectedAiModel is not { } model)
        {
            return;
        }

        IsGenerating = true;
        ClearMessages();
        try
        {
            var candidates = await _service.GenerateLsiAsync(row.Id, model, CancellationToken.None);
            if (!ReferenceEquals(row, Selected))
            {
                return;
            }

            LsiCandidates.Clear();
            foreach (var candidate in candidates)
            {
                LsiCandidates.Add(new LsiCandidateViewModel(candidate));
            }

            HasLsiCandidates = LsiCandidates.Count > 0;
        }
        catch (KeywordSourceException ex)
        {
            ShowError(ex.Message, SettingsViewModel.AiTab);
        }
        catch (Exception ex)
        {
            ShowError($"Không tạo được LSI: {ex.Message}", SettingsViewModel.AiTab);
        }
        finally
        {
            IsGenerating = false;
        }
    }

    [RelayCommand]
    private Task SaveLsiAsync()
    {
        var chosen = LsiCandidates.Where(c => c.IsChecked && c.IsEnabled).Select(c => c.Candidate).ToList();
        if (Selected is not { } row || chosen.Count == 0)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await _service.SaveLsiAsync(row.Id, chosen, LsiSource.Ai, CancellationToken.None);
            LsiCandidates.Clear();
            HasLsiCandidates = false;
            await ReloadLsiAsync(row);
            Notice = $"Đã lưu {chosen.Count} LSI.";
        });
    }

    [RelayCommand]
    private void CancelLsiPreview()
    {
        LsiCandidates.Clear();
        HasLsiCandidates = false;
    }

    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private Task AddManualLsiAsync()
    {
        var text = KeywordInput.Clean(ManualLsiText);
        if (Selected is not { } row || text.Length == 0)
        {
            return Task.CompletedTask;
        }

        if (!KeywordInput.IsValid(text))
        {
            ShowError($"LSI tối đa {KeywordInput.MaxLength} ký tự và {KeywordInput.MaxWords} từ.", null);
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await _service.SaveLsiAsync(row.Id, [new LsiCandidate(text, null, false)], LsiSource.Manual, CancellationToken.None);
            ManualLsiText = string.Empty;
            await ReloadLsiAsync(row);
        });
    }

    [RelayCommand]
    private Task DeleteLsiAsync(LsiDto? lsi) => Selected is not { } row || lsi is null
        ? Task.CompletedTask
        : RunAsync(async () =>
        {
            await _service.DeleteLsiAsync(lsi.Id, CancellationToken.None);
            await ReloadLsiAsync(row);
        });

    [RelayCommand]
    private void OpenSettings(int? tab) => SettingsOpener?.Invoke(tab ?? ErrorSettingsTab ?? SettingsViewModel.AiTab);

    [RelayCommand]
    private void DismissError() => ClearMessages();

    private async Task ReloadAsync()
    {
        var keywords = await _service.ListAsync(CancellationToken.None);
        var groups = await _service.ListGroupsAsync(CancellationToken.None);
        ApplyGroups(groups);
        ApplyRows(keywords);
        ApplyAiModels(_service.ListAiModels());
        ApplyFilter();
        if (Selected is { } selected)
        {
            ShowGroupsOf(selected);
        }
    }

    private void ApplyRows(IReadOnlyList<KeywordDto> keywords)
    {
        var existing = Rows.ToDictionary(r => r.Id);
        var ids = keywords.Select(k => k.Id).ToHashSet();
        foreach (var gone in Rows.Where(r => !ids.Contains(r.Id)).ToList())
        {
            Rows.Remove(gone);
        }

        foreach (var keyword in keywords)
        {
            if (existing.TryGetValue(keyword.Id, out var row))
            {
                row.Update(keyword);
            }
            else
            {
                Rows.Add(new KeywordRowViewModel(keyword));
            }
        }

        HasRows = Rows.Count > 0;
        if (Selected is { } selected && !ids.Contains(selected.Id))
        {
            Selected = null;
        }

        SetSelectedRows([.. _selectedRows.Where(r => ids.Contains(r.Id))]);
        UpdateHasFilterResults();
        if (!Rows.Any(r => r.IsRejected))
        {
            // Đã xóa hết từ bị loại: quay lại danh sách đầy đủ.
            ShowRejectedOnly = false;
        }
    }

    private void ApplyGroups(IReadOnlyList<KeywordGroupDto> groups)
    {
        _groups.Clear();
        foreach (var group in groups)
        {
            _groups[group.Id] = group;
        }

        var selectedId = SelectedGroup.Group?.Id;
        GroupFilters.Clear();
        GroupFilters.Add(AllGroups);
        foreach (var group in groups.OrderBy(g => g.Name, StringComparer.Create(KeywordRowViewModel.Vietnamese, true)))
        {
            GroupFilters.Add(new GroupFilterItem(group, group.Name));
        }

        SelectedGroup = GroupFilters.FirstOrDefault(g => g.Group?.Id == selectedId) ?? AllGroups;
        GroupEditors.Clear();
        foreach (var item in GroupFilters.Skip(1))
        {
            GroupEditors.Add(new GroupEditItem(item.Group!));
        }
    }

    /// <summary>Đọc lại danh sách AI đang bật (vd. khi quay lại trang sau khi sửa Cài đặt → AI).</summary>
    public void RefreshAiModels()
    {
        ApplyAiModels(_service.ListAiModels());
        Import.RefreshAiModels();
    }

    private void ApplyAiModels(IReadOnlyList<AiModelChoice> models)
    {
        var previous = SelectedAiModel;
        AiModels.Clear();
        foreach (var model in models)
        {
            AiModels.Add(model);
        }

        // Lựa chọn được giữ trong phiên làm việc nếu AI đó vẫn còn bật.
        SelectedAiModel = AiModels.FirstOrDefault(m => m == previous)
            ?? AiModels.FirstOrDefault(m => m.IsDefault)
            ?? AiModels.FirstOrDefault();
        HasAiModels = AiModels.Count > 0;
        ShowAiSelector = AiModels.Count > 1;
        UpdateFilterScope(_filterScope);
    }

    private void ApplyFilter()
    {
        var search = SearchText.Trim();
        var group = SelectedGroup.Group?.Id;
        var minVolume = ParseVolume(MinVolumeText);
        var matching = Rows
            .Where(r => search.Length == 0 || r.Text.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .Where(r => group is null || r.GroupIds.Contains(group.Value))
            .Where(r => minVolume is null || r.Volume >= minVolume)
            .OrderBy(r => r.Volume is null)
            .ThenByDescending(r => r.Volume)
            .ThenBy(r => r.Text, StringComparer.Create(KeywordRowViewModel.Vietnamese, true))
            .ToList();
        var visible = ShowRejectedOnly ? matching.Where(r => r.IsRejected).ToList() : matching;

        VisibleRows.Clear();
        foreach (var row in visible)
        {
            VisibleRows.Add(row);
        }

        HasVisibleRows = VisibleRows.Count > 0;
        var sum = visible.Sum(r => r.Volume ?? 0);
        var missing = visible.Count(r => r.Volume is null);
        SummaryText = string.Create(KeywordRowViewModel.Vietnamese, $"{visible.Count} từ khóa · tổng {sum:N0} lượt/tháng")
            + (missing > 0 ? $" · {missing} từ chưa có số liệu" : string.Empty);
        UnassignCommand.NotifyCanExecuteChanged();
        UpdateFilterScope(matching.Count);
        Grouping?.UpdateScope();
    }

    private static long? ParseVolume(string text)
    {
        var digits = new string([.. text.Where(char.IsAsciiDigit)]);
        return digits.Length > 0 && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private async Task LoadDetailAsync(KeywordRowViewModel? row)
    {
        Lsi.Clear();
        SelectedGroups.Clear();
        if (row is null)
        {
            return;
        }

        ShowGroupsOf(row);
        try
        {
            await ReloadLsiAsync(row);
        }
        catch (Exception ex)
        {
            ShowError($"Không tải được LSI: {ex.Message}", null);
        }
    }

    private async Task ReloadLsiAsync(KeywordRowViewModel row)
    {
        var lsi = await _service.ListLsiAsync(row.Id, CancellationToken.None);
        row.LsiCount = lsi.Count;
        if (!ReferenceEquals(row, Selected))
        {
            return;
        }

        Lsi.Clear();
        foreach (var item in lsi)
        {
            Lsi.Add(item);
        }
    }

    private void ShowGroupsOf(KeywordRowViewModel row)
    {
        SelectedGroups.Clear();
        foreach (var id in row.GroupIds)
        {
            if (_groups.TryGetValue(id, out var group))
            {
                SelectedGroups.Add(group);
            }
        }
    }

    private List<long> SelectedIds() => [.. ActionSelection.Select(row => row.Id)];

    private async Task RunAsync(Func<Task> action)
    {
        ClearMessages();
        try
        {
            await action();
        }
        catch (KeywordSourceException ex)
        {
            ShowError(ex.Message, null);
        }
        catch (Exception ex)
        {
            ShowError($"Không thực hiện được: {ex.Message}", null);
        }
    }

    private void ShowError(string message, int? settingsTab)
    {
        Notice = null;
        ErrorMessage = message;
        ErrorSettingsTab = settingsTab;
        if (settingsTab == SettingsViewModel.AiTab)
        {
            _dialogs.ShowError(message);
        }
    }

    private void ClearMessages()
    {
        ErrorMessage = null;
        ErrorSettingsTab = null;
        Notice = null;
    }
}
