using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;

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

/// <summary>"Gom nhóm bằng AI": AI đề xuất nhóm → người dùng chốt → AI xếp từ → xem trước rồi lưu. Trước khi bấm Lưu không ghi gì.</summary>
public sealed partial class KeywordGroupingViewModel(IKeywordService service, GroupingHost host) : ObservableObject
{
    private IReadOnlyList<KeywordRowViewModel> _rows = [];
    private CancellationTokenSource? _cancel;
    private int _scope;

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
    [NotifyCanExecuteChangedFor(nameof(ProposeCommand), nameof(AssignCommand), nameof(SaveCommand), nameof(BackCommand), nameof(AddDraftCommand), nameof(RemoveDraftCommand))]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorText { get; private set; }

    public ObservableCollection<GroupDraftViewModel> Drafts { get; } = [];

    [ObservableProperty]
    public partial string NewDraftName { get; set; } = string.Empty;

    public ObservableCollection<GroupResultViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial string UnassignedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SaveText { get; private set; } = string.Empty;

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

    private bool CanAssign() => !IsBusy && host.Model() is not null;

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

        var members = groups.Select(_ => new List<KeywordRowViewModel>()).ToList();
        var completed = await RunAsync($"Đang xếp từ vào nhóm… lô 1/{Lots(_rows.Count, KeywordService.AiFilterLotSize)}", async ct =>
        {
            await foreach (var lot in service.AssignGroupsWithAiAsync([.. _rows.Select(r => r.Text)], [.. groups.Select(g => g.Name)], model, ct))
            {
                for (var i = 0; i < lot.GroupIndexes.Count; i++)
                {
                    if (lot.GroupIndexes[i] is { } index)
                    {
                        members[index].Add(_rows[lot.Start + i]);
                    }
                }

                ReportLot("Đang xếp từ vào nhóm…", lot.Number, lot.Total, lot.Error);
            }
        });

        var assigned = members.Sum(m => m.Count);
        if (assigned == 0)
        {
            if (completed)
            {
                ErrorText ??= "AI chưa xếp được từ nào vào các nhóm này. Hãy sửa nhóm hoặc chọn AI khác.";
            }

            return;
        }

        ClearResults();
        foreach (var result in groups
            .Select((g, i) => new GroupResultViewModel(g.Name, g.IsExisting, members[i]))
            .Where(r => r.Rows.Count > 0)
            .OrderByDescending(r => r.Volume)
            .ThenByDescending(r => r.Rows.Count))
        {
            result.PropertyChanged += OnResultChanged;
            Results.Add(result);
        }

        var left = _rows.Count - assigned;
        UnassignedText = left == 0
            ? "Mọi từ đều đã có nhóm."
            : string.Create(KeywordRowViewModel.Vietnamese, $"{left:N0} từ chưa xếp được, sẽ để nguyên chưa có nhóm.");
        UpdateSaveText();
        Step = GroupingStep.Review;
    }

    private bool CanGoBack() => !IsBusy;

    /// <summary>Xem trước → sửa nhóm → bắt đầu lại.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        ErrorText = null;
        Step = Step == GroupingStep.Review ? GroupingStep.Edit : GroupingStep.Start;
    }

    private bool CanSave() => !IsBusy && Results.Any(r => r.IsChecked);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var chosen = Results.Where(r => r.IsChecked).ToList();
        var savedGroups = 0;
        var savedWords = 0;
        string? failure = null;
        await RunAsync("Đang lưu nhóm…", async _ =>
        {
            foreach (var result in chosen)
            {
                // Từ có thể đã bị xóa trong lúc xem trước.
                var alive = host.ExistingIds();
                List<long> ids = [.. result.Rows.Select(r => r.Id).Where(alive.Contains)];
                if (ids.Count > 0)
                {
                    try
                    {
                        await service.AssignAsync(ids, result.Name, CancellationToken.None);
                    }
                    catch (Exception ex)
                    {
                        failure = $"Mới lưu được {savedGroups}/{chosen.Count} nhóm: {ex.Message}. Bấm Lưu để lưu tiếp phần còn lại.";
                        break;
                    }

                    savedGroups++;
                    savedWords += ids.Count;
                }

                result.PropertyChanged -= OnResultChanged;
                Results.Remove(result);
            }
        });

        UpdateSaveText();
        if (failure is not null)
        {
            await host.ReloadAsync(null);
            ErrorText = failure;
            return;
        }

        ClearResults();
        Drafts.Clear();
        _rows = [];
        Step = GroupingStep.Start;
        IsOpen = false;
        await host.ReloadAsync(string.Create(KeywordRowViewModel.Vietnamese, $"Đã xếp {savedWords:N0} từ khóa vào {savedGroups:N0} nhóm."));
    }

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    /// <summary>Chạy một bước; trả về false khi bị hủy hoặc hỏng giữa chừng (kết quả các lô đã xong vẫn dùng được).</summary>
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

    private void ReportLot(string action, int number, int total, string? error)
    {
        if (error is not null)
        {
            // Báo ngay lô lỗi đầu tiên để người dùng hủy sớm khi sai API key hay hết hạn mức.
            ErrorText ??= $"Lô {number}/{total} bị lỗi: {error}";
        }

        if (number < total)
        {
            ProgressText = $"{action} lô {number + 1}/{total}";
        }
    }

    private void ClearResults()
    {
        foreach (var result in Results)
        {
            result.PropertyChanged -= OnResultChanged;
        }

        Results.Clear();
    }

    private void OnResultChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => UpdateSaveText();

    private void UpdateSaveText()
    {
        var chosen = Results.Where(r => r.IsChecked).ToList();
        SaveText = string.Create(KeywordRowViewModel.Vietnamese, $"Lưu {chosen.Count:N0} nhóm · {chosen.Sum(r => r.Rows.Count):N0} từ");
        SaveCommand.NotifyCanExecuteChanged();
    }

    private static int Lots(int count, int size) => (count + size - 1) / size;
}

/// <summary>Một nhóm trong bước chốt; nhóm đã có trong kho không đổi tên được ở đây (đổi ở "Quản lý nhóm").</summary>
public sealed partial class GroupDraftViewModel(string name, bool isExisting) : ObservableObject
{
    public bool IsExisting { get; } = isExisting;

    [ObservableProperty]
    public partial string Name { get; set; } = name;
}

/// <summary>Một nhóm trong bước xem trước.</summary>
public sealed partial class GroupResultViewModel(string name, bool isExisting, IReadOnlyList<KeywordRowViewModel> rows) : ObservableObject
{
    private const int MaxWordsShown = 200;

    public string Name { get; } = name;

    public IReadOnlyList<KeywordRowViewModel> Rows { get; } = rows;

    public long Volume { get; } = rows.Sum(r => r.Volume ?? 0);

    public string SummaryText { get; } = string.Create(
        KeywordRowViewModel.Vietnamese, $"{rows.Count:N0} từ · {rows.Sum(r => r.Volume ?? 0):N0} lượt/tháng{(isExisting ? " · nhóm đã có" : "")}");

    public string WordsText { get; } = string.Join(", ", rows.Take(MaxWordsShown).Select(r => r.Text))
        + (rows.Count > MaxWordsShown ? string.Create(KeywordRowViewModel.Vietnamese, $"… và {rows.Count - MaxWordsShown:N0} từ nữa") : string.Empty);

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;
}
