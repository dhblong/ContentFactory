using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>
/// "Lọc từ khóa" cho các từ đã có trong kho: regex loại từ lạ, phần còn lại gửi AI theo lô.
/// Không xóa gì: từ bị loại được tick sẵn và hiện riêng để người dùng xem lại rồi tự bấm Xóa.
/// </summary>
public sealed partial class KeywordsViewModel
{
    private int _filterScope;

    [ObservableProperty]
    public partial bool IsFilterOpen { get; set; }

    /// <summary>Chủ đề để AI loại từ lạc đề; để trống thì chỉ loại từ rác.</summary>
    [ObservableProperty]
    public partial string FilterTopic { get; set; } = string.Empty;

    /// <summary>Danh sách chỉ hiện các từ bị loại ở lần lọc gần nhất.</summary>
    [ObservableProperty]
    public partial bool ShowRejectedOnly { get; set; }

    [ObservableProperty]
    public partial bool HasFilterResults { get; private set; }

    /// <summary>Số từ sẽ kiểm tra và số lần gọi AI, để biết trước chi phí.</summary>
    [ObservableProperty]
    public partial string FilterScopeText { get; private set; } = string.Empty;

    partial void OnShowRejectedOnlyChanged(bool value) => ApplyFilter();

    [RelayCommand]
    private void ToggleFilter()
    {
        IsFilterOpen = !IsFilterOpen;
        Grouping.IsOpen = Grouping.IsOpen && !IsFilterOpen;
    }

    private bool CanFilterKeywords() => _filterScope > 0 && !IsRefreshing;

    [RelayCommand(CanExecute = nameof(CanFilterKeywords))]
    private async Task FilterKeywordsAsync()
    {
        ClearMessages();
        ResetFilterResults();
        var rows = VisibleRows.ToList();
        var model = SelectedAiModel;
        var topic = FilterTopic.Trim();
        var uncheckedCount = 0;
        string? firstError = null;
        var cancelled = false;

        using var cancel = new CancellationTokenSource();
        _refresh = cancel;
        IsRefreshing = true;
        RefreshProgressText = "Đang lọc ký tự lạ…";
        try
        {
            foreach (var row in rows.Where(r => KeywordInput.IsStrange(r.Text)))
            {
                row.MarkStrange();
            }

            var toJudge = rows.Where(r => !r.IsRejected).ToList();
            if (model is not null && toJudge.Count > 0)
            {
                RefreshProgressText = $"Đang lọc bằng AI… lô 1/{AiLots(toJudge.Count)}";
                await foreach (var lot in _service.FilterWithAiAsync([.. toJudge.Select(r => r.Text)], topic, model, cancel.Token))
                {
                    for (var i = 0; i < lot.Verdicts.Count; i++)
                    {
                        toJudge[lot.Start + i].ApplyVerdict(lot.Verdicts[i]);
                    }

                    uncheckedCount += lot.Verdicts.Count(v => v == KeywordVerdict.Unchecked);
                    if (firstError is null && lot.Error is not null)
                    {
                        // Báo ngay để người dùng hủy sớm khi sai API key hay hết hạn mức.
                        firstError = lot.Error;
                        ShowError(firstError, SettingsViewModel.AiTab);
                    }

                    if (lot.Number < lot.Total)
                    {
                        RefreshProgressText = $"Đang lọc bằng AI… lô {lot.Number + 1}/{lot.Total}";
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            cancelled = true;
        }
        catch (Exception ex)
        {
            cancelled = true;
            ShowError($"Không lọc được bằng AI: {ex.Message}", null);
        }
        finally
        {
            _refresh = null;
            IsRefreshing = false;
            RefreshProgressText = string.Empty;
        }

        ShowFilterResults(rows, cancelled);
        if (uncheckedCount > 0)
        {
            ErrorMessage = string.Create(
                KeywordRowViewModel.Vietnamese, $"AI chưa kiểm tra {uncheckedCount:N0} từ: {firstError ?? "AI bỏ sót khi trả lời."}");
            if (firstError is null)
            {
                _dialogs.ShowError(ErrorMessage);
            }
        }
    }

    /// <summary>Bỏ kết quả lọc: bỏ tick và hiện lại toàn bộ danh sách.</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void ClearFilterResults() => ResetFilterResults();

    private void ResetFilterResults()
    {
        foreach (var row in Rows)
        {
            row.ClearFilterResult();
        }

        SetSelectedRows([]);
        HasFilterResults = false;
        ShowRejectedOnly = false;
        ApplyFilter();
    }

    private void ShowFilterResults(IReadOnlyList<KeywordRowViewModel> rows, bool cancelled)
    {
        // Danh sách có thể đã tải lại trong lúc AI chạy; chỉ tick các dòng còn tồn tại.
        var alive = Rows.ToHashSet();
        var rejected = rows.Where(r => r.IsRejected && alive.Contains(r)).ToList();
        SetSelectedRows(rejected);
        UpdateHasFilterResults();
        ShowRejectedOnly = rejected.Count > 0;

        var vi = KeywordRowViewModel.Vietnamese;
        var found = string.Join(", ", rejected
            .GroupBy(r => r.FilterText)
            .Select(g => string.Create(vi, $"{g.Count():N0} {FilterLabel(g.Key)}")));
        Notice = (cancelled, rejected.Count) switch
        {
            (true, 0) => "Đã dừng lọc, chưa có từ nào bị loại.",
            (true, _) => $"Đã hủy lọc giữa chừng: {found}. {ReviewHint}",
            (false, 0) => string.Create(vi, $"Đã lọc {rows.Count:N0} từ khóa, không có từ nào bị loại."),
            _ => string.Create(vi, $"Đã lọc {rows.Count:N0} từ khóa: {found}. {ReviewHint}"),
        };
    }

    private const string ReviewHint = "Các từ này đã được tick; bỏ tick từ muốn giữ rồi bấm Xóa đã chọn.";

    private static string FilterLabel(string filterText) =>
        filterText.StartsWith("AI: ", StringComparison.Ordinal) ? filterText["AI: ".Length..] : filterText.ToLower(KeywordRowViewModel.Vietnamese);

    private void UpdateHasFilterResults() => HasFilterResults = Rows.Any(r => r.FilterText.Length > 0);

    private void UpdateFilterScope(int count)
    {
        _filterScope = count;
        FilterScopeText = count == 0
            ? "Không có từ nào đang hiện để lọc."
            : string.Create(KeywordRowViewModel.Vietnamese, $"Sẽ kiểm tra {count:N0} từ đang hiện")
                + (HasAiModels ? string.Create(KeywordRowViewModel.Vietnamese, $", tối đa {AiLots(count):N0} lần gọi AI.") : ".");
        FilterKeywordsCommand.NotifyCanExecuteChanged();
    }

    private static int AiLots(int count) => (count + KeywordService.AiFilterLotSize - 1) / KeywordService.AiFilterLotSize;
}
