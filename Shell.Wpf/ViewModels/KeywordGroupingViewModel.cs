using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public enum GroupingStep
{
    Start,
    Edit,
    Review,
}

/// <summary>Những gì khung gom nhóm cần từ trang Từ khóa.</summary>
public sealed record GroupingHost(
    Func<IReadOnlyList<KeywordRowViewModel>> VisibleRows,
    Func<IReadOnlyCollection<long>> ExistingIds,
    Func<IReadOnlyList<string>> GroupNames,
    Func<AiModelChoice?> Model,
    Func<string?, Task> ReloadAsync);

/// <summary>"Gom nhóm bằng AI": AI đề xuất nhóm → người dùng chốt → AI xếp từ, lô nào xong thì lưu luôn lô đó → xem kết quả.</summary>
public sealed partial class KeywordGroupingViewModel(IKeywordService service, IDialogService dialogs, GroupingHost host) : ObservableObject
{
    private IReadOnlyList<KeywordRowViewModel> _rows = [];
    private CancellationTokenSource? _cancel;
    private int _scope;

    /// <summary>Từ đã lưu theo nhóm, tính từ lần đề xuất gần nhất.</summary>
    private readonly List<SavedGroup> _saved = [];

    /// <summary>AI đã xếp nhưng kho chưa ghi được; lưu lại mà không phải gọi AI lần nữa.</summary>
    private readonly List<PendingGroup> _unsaved = [];

    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStart), nameof(IsEditing), nameof(IsReviewing))]
    public partial GroupingStep Step { get; private set; }

    public bool IsStart => Step == GroupingStep.Start;

    public bool IsEditing => Step == GroupingStep.Edit;

    public bool IsReviewing => Step == GroupingStep.Review;

    /// <summary>Không gửi các từ đã thuộc nhóm nào đó.</summary>
    [ObservableProperty]
    public partial bool SkipGrouped { get; set; } = true;

    [ObservableProperty]
    public partial string ScopeText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(ProposeCommand), nameof(AssignCommand), nameof(SaveCommand), nameof(FinishCommand), nameof(BackCommand), nameof(AddDraftCommand), nameof(RemoveDraftCommand))]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorText { get; private set; }

    /// <summary>Lỗi nào hiện trong panel cũng báo bằng toast, để không bị bỏ sót khi đang cuộn hoặc ở trang khác.</summary>
    partial void OnErrorTextChanged(string? value)
    {
        if (value is not null)
        {
            dialogs.ShowError(value);
        }
    }

    public ObservableCollection<GroupDraftViewModel> Drafts { get; } = [];

    [ObservableProperty]
    public partial string NewDraftName { get; set; } = string.Empty;

    public ObservableCollection<GroupResultViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial string UnassignedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SaveText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasUnsaved { get; private set; }

    partial void OnSkipGroupedChanged(bool value) => UpdateScope();

    /// <summary>Trang gọi khi danh sách đang hiện hoặc AI đang chọn thay đổi.</summary>
    public void UpdateScope()
    {
        var visible = host.VisibleRows();
        _scope = RowsToSend(visible).Count;
        var skipped = visible.Count - _scope;
        var calls = Lots(_scope, KeywordService.AiProposeLotSize) + Lots(_scope, KeywordService.AiFilterLotSize);
        var vi = KeywordRowViewModel.Vietnamese;
        ScopeText = (_scope == 0 ? "Không có từ nào để gom nhóm" : string.Create(vi, $"Sẽ gom {_scope:N0} từ đang hiện, khoảng {calls:N0} lần gọi AI"))
            + (skipped > 0 ? string.Create(vi, $" (bỏ qua {skipped:N0} từ đã có nhóm).") : ".");
        ProposeCommand.NotifyCanExecuteChanged();
        AssignCommand.NotifyCanExecuteChanged();
    }

    private List<KeywordRowViewModel> RowsToSend(IEnumerable<KeywordRowViewModel> rows) =>
        [.. rows.Where(r => !SkipGrouped || r.GroupIds.Count == 0)];

    private bool CanPropose() => !IsBusy && _scope > 0 && host.Model() is not null;

    [RelayCommand(CanExecute = nameof(CanPropose))]
    private async Task ProposeAsync()
    {
        if (host.Model() is not { } model)
        {
            return;
        }

        _rows = RowsToSend(host.VisibleRows());
        _saved.Clear();
        _unsaved.Clear();
        var existing = host.GroupNames();
        Drafts.Clear();
        foreach (var name in existing)
        {
            Drafts.Add(new GroupDraftViewModel(name, isExisting: true));
        }

        var completed = await RunAsync($"Đang đề xuất nhóm… lô 1/{Lots(_rows.Count, KeywordService.AiProposeLotSize)}", async ct =>
        {
            await foreach (var lot in service.ProposeGroupsAsync([.. _rows.Select(r => r.Text)], existing, model, ct))
            {
                foreach (var name in lot.NewGroups)
                {
                    Drafts.Add(new GroupDraftViewModel(name, isExisting: false));
                }

                ReportLot("Đang đề xuất nhóm…", lot.Number, lot.Total, lot.Error);
            }
        });

        if (Drafts.Any(d => !d.IsExisting) || (completed && ErrorText is null && Drafts.Count > 0))
        {
            Step = GroupingStep.Edit;
        }
        else if (completed)
        {
            ErrorText ??= "AI chưa đề xuất được nhóm nào. Hãy thử lại hoặc chọn AI khác.";
        }
    }

    private bool CanEditDrafts() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanEditDrafts))]
    private void AddDraft()
    {
        var name = KeywordInput.Clean(NewDraftName);
        if (name.Length == 0)
        {
            return;
        }

        if (Drafts.All(d => KeywordInput.Key(d.Name) != KeywordInput.Key(name)))
        {
            Drafts.Add(new GroupDraftViewModel(name, isExisting: false));
        }

        NewDraftName = string.Empty;
    }

    [RelayCommand(CanExecute = nameof(CanEditDrafts))]
    private void RemoveDraft(GroupDraftViewModel? draft)
    {
        if (draft is not null)
        {
            Drafts.Remove(draft);
        }
    }

    private bool CanAssign() => !IsBusy && _rows.Count > 0 && host.Model() is not null;

    [RelayCommand(CanExecute = nameof(CanAssign))]
    private async Task AssignAsync()
    {
        if (host.Model() is not { } model)
        {
            return;
        }

        // Tên trùng (bỏ qua hoa thường) là một nhóm; nhóm đã có đứng trước nên giữ cách viết trong kho.
        var groups = Drafts
            .Select(d => (Name: KeywordInput.Clean(d.Name), d.IsExisting))
            .Where(g => g.Name.Length > 0)
            .OrderByDescending(g => g.IsExisting)
            .DistinctBy(g => KeywordInput.Key(g.Name), StringComparer.Ordinal)
            .ToList();
        if (groups.Count == 0)
        {
            ErrorText = "Cần ít nhất một nhóm.";
            return;
        }

        if (groups.FirstOrDefault(g => g.Name.Length > KeywordService.MaxGroupNameLength).Name is { } tooLong)
        {
            ErrorText = $"Tên nhóm tối đa {KeywordService.MaxGroupNameLength} ký tự: \"{tooLong[..40]}…\".";
            return;
        }

        var rows = _rows;
        _unsaved.Clear();
        var before = SavedWords;
        string? failure = null;
        var completed = await RunAsync($"Đang xếp từ vào nhóm… lô 1/{Lots(rows.Count, KeywordService.AiFilterLotSize)}", async ct =>
        {
            await foreach (var lot in service.AssignGroupsWithAiAsync([.. rows.Select(r => r.Text)], [.. groups.Select(g => g.Name)], model, ct))
            {
                _unsaved.AddRange(lot.GroupIndexes
                    .Select((index, i) => (Index: index, Row: rows[lot.Start + i]))
                    .Where(x => x.Index is not null)
                    .GroupBy(x => x.Index!.Value, x => x.Row)
                    .Select(g => new PendingGroup(groups[g.Key].Name, groups[g.Key].IsExisting, [.. g])));
                if (await SavePendingAsync() is { } error)
                {
                    // Kho không ghi được thì gửi tiếp chỉ tốn tiền AI.
                    failure = $"Không lưu được lô {lot.Number}/{lot.Total} nên đã dừng: {error}. Bấm Lưu lại khi kho hoạt động trở lại.";
                    break;
                }

                ReportLot("Đang xếp từ vào nhóm…", lot.Number, lot.Total, lot.Error, SavedWords - before);
            }
        });

        var savedNow = SavedWords - before;
        if (savedNow == 0 && _unsaved.Count == 0)
        {
            if (completed)
            {
                ErrorText ??= "AI chưa xếp được từ nào vào các nhóm này. Hãy sửa nhóm hoặc chọn AI khác.";
            }

            return;
        }

        await ShowSavedAsync(savedNow);
        Step = GroupingStep.Review;
        if (failure is not null)
        {
            ErrorText = failure;
        }
    }

    private int SavedWords => _saved.Sum(g => g.Rows.Count);

    /// <summary>Ghi các nhóm đang chờ vào kho; trả về lỗi và giữ lại phần chưa ghi được.</summary>
    private async Task<string?> SavePendingAsync()
    {
        while (_unsaved.Count > 0)
        {
            var group = _unsaved[0];

            // Từ có thể đã bị xóa trong lúc chờ AI.
            var alive = host.ExistingIds();
            List<KeywordRowViewModel> rows = [.. group.Rows.Where(r => alive.Contains(r.Id))];
            if (rows.Count > 0)
            {
                try
                {
                    // Không hủy giữa chừng: lô đã trả tiền AI thì phải được lưu.
                    await service.AssignAsync([.. rows.Select(r => r.Id)], group.Name, CancellationToken.None);
                }
                catch (Exception ex)
                {
                    return ex.Message;
                }

                var key = KeywordInput.Key(group.Name);
                var saved = _saved.Find(g => KeywordInput.Key(g.Name) == key);
                if (saved is null)
                {
                    _saved.Add(saved = new SavedGroup(group.Name, group.IsExisting, []));
                }

                saved.Rows.AddRange(rows);
            }

            var done = group.Rows.ToHashSet();
            _rows = [.. _rows.Where(r => !done.Contains(r))];
            _unsaved.RemoveAt(0);
        }

        return null;
    }

    /// <summary>Dựng lại bước kết quả và tải lại trang để thấy nhóm mới.</summary>
    private async Task ShowSavedAsync(int savedNow)
    {
        Results.Clear();
        foreach (var result in _saved
            .Select(g => new GroupResultViewModel(g.Name, g.IsExisting, [.. g.Rows]))
            .OrderByDescending(r => r.Volume)
            .ThenByDescending(r => r.Rows.Count))
        {
            Results.Add(result);
        }

        // Nhóm vừa lưu nay đã có trong kho, đổi tên ở bước chốt sẽ tạo ra nhóm khác.
        var savedKeys = _saved.Select(g => KeywordInput.Key(g.Name)).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < Drafts.Count; i++)
        {
            if (!Drafts[i].IsExisting && savedKeys.Contains(KeywordInput.Key(Drafts[i].Name)))
            {
                Drafts[i] = new GroupDraftViewModel(KeywordInput.Clean(Drafts[i].Name), isExisting: true);
            }
        }

        var vi = KeywordRowViewModel.Vietnamese;
        var waiting = _unsaved.Sum(g => g.Rows.Count);
        var left = _rows.Count - waiting;
        UnassignedText = left > 0 ? string.Create(vi, $"{left:N0} từ chưa xếp được, vẫn chưa có nhóm.")
            : waiting > 0 ? string.Empty
            : "Mọi từ đều đã có nhóm.";
        SaveText = string.Create(vi, $"Lưu lại {waiting:N0} từ");
        HasUnsaved = waiting > 0;
        AssignCommand.NotifyCanExecuteChanged();
        if (savedNow > 0)
        {
            await host.ReloadAsync(string.Create(vi, $"Đã xếp và lưu {SavedWords:N0} từ khóa vào {_saved.Count:N0} nhóm."));
        }
    }

    private bool CanGoBack() => !IsBusy;

    /// <summary>Kết quả → sửa nhóm để xếp tiếp phần còn lại → bắt đầu lại.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        ErrorText = null;
        Step = Step == GroupingStep.Review && _rows.Count > 0 ? GroupingStep.Edit : GroupingStep.Start;
    }

    private bool CanSave() => !IsBusy && HasUnsaved;

    /// <summary>Lưu lại phần AI đã xếp mà lần trước kho không ghi được.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var before = SavedWords;
        string? error = null;
        await RunAsync("Đang lưu nhóm…", async _ => error = await SavePendingAsync());
        await ShowSavedAsync(SavedWords - before);
        if (error is not null)
        {
            ErrorText = $"Vẫn chưa lưu được: {error}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Finish()
    {
        ErrorText = null;
        Results.Clear();
        Drafts.Clear();
        _saved.Clear();
        _unsaved.Clear();
        _rows = [];
        HasUnsaved = false;
        Step = GroupingStep.Start;
        IsOpen = false;
    }

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    /// <summary>Chạy một bước; trả về false khi bị hủy hoặc hỏng giữa chừng (các lô đã xong vẫn được giữ).</summary>
    private async Task<bool> RunAsync(string progress, Func<CancellationToken, Task> action)
    {
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        ErrorText = null;
        ProgressText = progress;
        IsBusy = true;
        try
        {
            await action(cancel.Token);
            return true;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            ErrorText = $"Không thực hiện được: {ex.Message}";
            return false;
        }
        finally
        {
            _cancel = null;
            IsBusy = false;
            ProgressText = string.Empty;
        }
    }

    private void ReportLot(string action, int number, int total, string? error, int saved = 0)
    {
        if (error is not null)
        {
            // Báo ngay lô lỗi đầu tiên để người dùng hủy sớm khi sai API key hay hết hạn mức.
            ErrorText ??= $"Lô {number}/{total} bị lỗi: {error}";
        }

        if (number < total)
        {
            ProgressText = $"{action} lô {number + 1}/{total}"
                + (saved > 0 ? string.Create(KeywordRowViewModel.Vietnamese, $" · đã lưu {saved:N0} từ") : string.Empty);
        }
    }

    private static int Lots(int count, int size) => (count + size - 1) / size;

    private sealed record SavedGroup(string Name, bool IsExisting, List<KeywordRowViewModel> Rows);

    private sealed record PendingGroup(string Name, bool IsExisting, IReadOnlyList<KeywordRowViewModel> Rows);
}

/// <summary>Một nhóm trong bước chốt; nhóm đã có trong kho không đổi tên được ở đây (đổi ở "Quản lý nhóm").</summary>
public sealed partial class GroupDraftViewModel(string name, bool isExisting) : ObservableObject
{
    public bool IsExisting { get; } = isExisting;

    [ObservableProperty]
    public partial string Name { get; set; } = name;
}

/// <summary>Một nhóm đã lưu trong bước kết quả.</summary>
public sealed class GroupResultViewModel(string name, bool isExisting, IReadOnlyList<KeywordRowViewModel> rows)
{
    private const int MaxWordsShown = 200;

    public string Name { get; } = name;

    public IReadOnlyList<KeywordRowViewModel> Rows { get; } = rows;

    public long Volume { get; } = rows.Sum(r => r.Volume ?? 0);

    public string SummaryText { get; } = string.Create(
        KeywordRowViewModel.Vietnamese, $"{rows.Count:N0} từ · {rows.Sum(r => r.Volume ?? 0):N0} lượt/tháng{(isExisting ? " · nhóm đã có" : "")}");

    public string WordsText { get; } = string.Join(", ", rows.Take(MaxWordsShown).Select(r => r.Text))
        + (rows.Count > MaxWordsShown ? string.Create(KeywordRowViewModel.Vietnamese, $"… và {rows.Count - MaxWordsShown:N0} từ nữa") : string.Empty);
}
