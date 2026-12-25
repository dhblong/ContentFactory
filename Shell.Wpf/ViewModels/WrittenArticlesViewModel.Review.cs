using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Phần chấm văn phong và duyệt bài.</summary>
public sealed partial class WrittenArticlesViewModel
{
    /// <summary>Từ điểm này và không có cảnh báo thì được duyệt nhiều bài một lần.</summary>
    private const int BulkApprovePoints = 90;

    private readonly Dictionary<ArticleKey, string> _reviewErrors = [];
    private ReviewGuide? _guide;
    private string? _savedReviewAiName;
    private (ArticleKey Key, WrittenArticle Original)? _edit;

    [ObservableProperty]
    public partial AiModelChoice? SelectedReviewModel { get; set; }

    [ObservableProperty]
    public partial string ThresholdText { get; set; } = ReviewSettings.DefaultThreshold.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial bool ReviewAfterWriting { get; set; }

    [ObservableProperty]
    public partial string ReviewButtonText { get; private set; } = "Chấm văn phong";

    [ObservableProperty]
    public partial string ReworkText { get; private set; } = "Viết lại bài bị trả";

    [ObservableProperty]
    public partial string BulkApproveText { get; private set; } = "Duyệt các bài tốt";

    [ObservableProperty]
    public partial string ReviewSummary { get; private set; } = string.Empty;

    /// <summary>Chỉ xuất bài đã duyệt.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportMarkdownCommand), nameof(ExportHtmlCommand))]
    public partial bool ExportOnlyApproved { get; set; } = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReturnCommand))]
    public partial string ReturnNote { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotEditing))]
    public partial bool IsEditing { get; private set; }

    public bool IsNotEditing => !IsEditing;

    [ObservableProperty]
    public partial string EditTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditMeta { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveEditCommand))]
    public partial string EditBody { get; set; } = string.Empty;

    /// <summary>Đang đọc đúng bản đang dùng, không phải bản cũ.</summary>
    public bool IsReadingCurrent => SelectedVersion is { } version && Selected?.Current?.Number == version.Article.Number;

    public bool HasUnsavedEdit => IsEditing && _edit is { } edit
        && (EditTitle, EditMeta, EditBody) != (edit.Original.Title ?? "", edit.Original.Meta ?? "", edit.Original.Body);

    private int Threshold => int.TryParse(ThresholdText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value <= 100 ? value : -1;

    partial void OnThresholdTextChanged(string value)
    {
        if (Threshold >= 0)
        {
            foreach (var item in Items)
            {
                item.Threshold = Threshold;
            }
        }

        UpdateSummary();
    }

    partial void OnSelectedReviewModelChanged(AiModelChoice? value) => UpdateSummary();

    private void RefreshReviewModels()
    {
        var previous = SelectedReviewModel?.Name ?? _savedReviewAiName;
        // Mặc định chọn AI khác AI viết, để không tự chấm bài của mình.
        SelectedReviewModel = AiModels.FirstOrDefault(m => m.Name == previous) ?? AiModels.FirstOrDefault(m => m.Name != SelectedAiModel?.Name) ?? AiModels.FirstOrDefault();
    }

    private List<WrittenItemViewModel> ToReview() => [.. Items.Where(i => i.Record is { } record && reviews.NeedsReview(record, Math.Max(Threshold, 0)))];

    private List<WrittenItemViewModel> ToRework() => [.. Items.Where(i => i.Review.Decision == ReviewDecision.Returned)];

    private List<WrittenItemViewModel> ToBulkApprove() => [.. Items.Where(i => i.IsPending && i.Status == ArticleStatus.Done && i.Review.Score?.Points >= BulkApprovePoints && !i.NeedsLook)];

    private void UpdateReviewSummary()
    {
        ReviewButtonText = ToReview().Count is > 0 and var review ? $"Chấm văn phong {review} bài" : "Chấm văn phong";
        ReworkText = ToRework().Count is > 0 and var rework ? $"Viết lại {rework} bài bị trả" : "Viết lại bài bị trả";
        BulkApproveText = ToBulkApprove().Count is > 0 and var good ? $"Duyệt {good} bài từ {BulkApprovePoints} điểm" : $"Duyệt bài từ {BulkApprovePoints} điểm";
        var written = Items.Where(i => i.HasContent).ToList();
        ReviewSummary = _guide is null
            ? "Chọn văn phong đã có quy tắc cho chiến dịch thì mới chấm được."
            : $"Đã duyệt {written.Count(i => i.Review.Decision == ReviewDecision.Approved)}/{written.Count} · trả lại {ToRework().Count} · chưa chấm {written.Count(i => i.Review.Score is null)}";
        NotifyReviewCommands();
    }

    private void NotifyReviewCommands()
    {
        ReviewCommand.NotifyCanExecuteChanged();
        RejudgeCommand.NotifyCanExecuteChanged();
        ReworkCommand.NotifyCanExecuteChanged();
        BulkApproveCommand.NotifyCanExecuteChanged();
        ApproveCommand.NotifyCanExecuteChanged();
        ReturnCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        SaveEditCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(IsReadingCurrent));
    }

    /// <returns>Null khi ô nhập sai, đã báo lý do.</returns>
    private ReviewSettings? ReadReviewSettings()
    {
        if (Threshold >= 0)
        {
            return new ReviewSettings(SelectedReviewModel?.Name, Threshold, ReviewAfterWriting);
        }

        ErrorText = "Ngưỡng điểm phải là số từ 0 đến 100. Đặt 0 nếu không muốn AI tự sửa.";
        return null;
    }

    private bool CanUseReviewer() => CanStart() && _guide is not null && SelectedReviewModel is not null && !IsEditing;

    private bool CanReview() => CanUseReviewer() && ToReview().Count > 0;

    [RelayCommand(CanExecute = nameof(CanReview))]
    private Task ReviewAsync() => ReviewAsync(ToReview, again: false);

    private bool CanRejudge() => CanUseReviewer() && Selected is { HasContent: true };

    /// <summary>Chấm lại riêng bài đang chọn, kể cả khi đã có điểm.</summary>
    [RelayCommand(CanExecute = nameof(CanRejudge))]
    private Task RejudgeAsync()
    {
        var key = Selected!.Job.Key;
        return ReviewAsync(() => _byKey.TryGetValue(key, out var item) && item.HasContent ? [item] : [], again: true);
    }

    private async Task ReviewAsync(Func<List<WrittenItemViewModel>> pick, bool again)
    {
        ErrorText = null;
        if (ReadSettings() is not { } settings || ReadReviewSettings() is not { } review || !await PrepareAsync() || _guide is not { } guide || SelectedReviewModel is not { } model)
        {
            return;
        }

        List<ArticleRecord> records = [.. pick().Select(i => i.Record!)];
        if (records.Count == 0)
        {
            Notice = "Không còn bài nào cần chấm.";
            return;
        }

        if (records.Count > 1)
        {
            var (least, most) = reviews.Estimate(records, guide, model, review.Threshold);
            if (!dialogs.Confirm(
                $"Chấm {records.Count} bài bằng {model.Name}? Bài dưới {review.Threshold} điểm được AI sửa một lần rồi chấm lại.\n\n"
                + $"Ước tính: {Describe(least)} nếu bài nào cũng đạt, {Describe(most)} nếu bài nào cũng phải sửa.\nĐã dùng: {Describe(_state.Spend)}\nMức trần: {DescribeCap(settings)}"))
            {
                return;
            }
        }

        _reviewErrors.Clear();
        Begin(async id => new RunResult(await ConsumeAsync(id, reviews.ReviewAsync(id, records, guide, model, settings, review, again, _pause.Token, _stop.Token)), null, "Đã chấm xong."));
    }

    private bool CanRework() => CanStart() && !IsEditing && ToRework().Count > 0;

    /// <summary>Dùng AI viết, vì đây là viết lại chứ không phải chấm.</summary>
    [RelayCommand(CanExecute = nameof(CanRework))]
    private async Task ReworkAsync()
    {
        ErrorText = null;
        if (ReadSettings() is not { } settings || !await PrepareAsync() || SelectedAiModel is not { } model || ToRework() is not { Count: > 0 } items)
        {
            return;
        }

        List<ArticleRecord> records = [.. items.Select(i => i.Record!)];
        _reviewErrors.Clear();
        Begin(async id => new RunResult(await ConsumeAsync(id, reviews.ReworkAsync(id, records, model, settings, _pause.Token, _stop.Token)), null, "Đã viết lại theo ghi chú. Các bài này đang chờ duyệt."));
    }

    private bool CanDecide() => Selected is { HasContent: true, Status: ArticleStatus.Done or ArticleStatus.Failed } && IsReadingCurrent && !IsEditing;

    private bool CanApprove() => CanDecide() && Selected!.Review.Decision != ReviewDecision.Approved;

    [RelayCommand(CanExecute = nameof(CanApprove))]
    private async Task ApproveAsync()
    {
        var item = Selected!;
        if (item.Current!.ToVerify is > 0 and var marks && !dialogs.Confirm($"Bài còn {marks} chỗ [CẦN KIỂM TRA]. Vẫn duyệt?"))
        {
            return;
        }

        await DecideAsync(item, ReviewDecision.Approved, null);
    }

    private bool CanReturn() => CanDecide() && !string.IsNullOrWhiteSpace(ReturnNote);

    [RelayCommand(CanExecute = nameof(CanReturn))]
    private async Task ReturnAsync()
    {
        if (await DecideAsync(Selected!, ReviewDecision.Returned, ReturnNote.Trim()))
        {
            ReturnNote = string.Empty;
        }
    }

    /// <summary>Ghi quyết định cho đúng bản đang đọc rồi sang bài chờ duyệt kế tiếp.</summary>
    private async Task<bool> DecideAsync(WrittenItemViewModel item, ReviewDecision decision, string? note)
    {
        ErrorText = null;
        if (_campaignId is not { } id)
        {
            return false;
        }

        var next = VisibleItems.SkipWhile(i => i != item).Skip(1).Concat(VisibleItems.TakeWhile(i => i != item)).FirstOrDefault(i => i.IsPending);
        if (!await TryDecideAsync(id, item, decision, note))
        {
            return false;
        }

        ApplyFilter();
        Selected = next is not null && VisibleItems.Contains(next) ? next : VisibleItems.Contains(item) ? item : VisibleItems.FirstOrDefault();
        UpdateSummary();
        return true;
    }

    private async Task<bool> TryDecideAsync(Guid id, WrittenItemViewModel item, ReviewDecision decision, string? note)
    {
        try
        {
            if (await reviews.DecideAsync(id, item.Job.Key, item.Current!.Number, decision, note, CancellationToken.None))
            {
                item.Record = item.Record! with { Review = item.Review with { Decision = decision, Note = note } };
                return true;
            }

            await LoadAsync();
            ErrorText = "Bài vừa có bản mới hơn nên chưa ghi quyết định. Hãy đọc lại bản mới.";
        }
        catch (Exception ex)
        {
            ErrorText = $"Không lưu được quyết định: {ex.Message}";
        }

        return false;
    }

    private bool CanBulkApprove() => IsIdle && !IsEditing && ToBulkApprove().Count > 0;

    [RelayCommand(CanExecute = nameof(CanBulkApprove))]
    private async Task BulkApproveAsync()
    {
        ErrorText = null;
        var items = ToBulkApprove();
        if (_campaignId is not { } id || !dialogs.Confirm($"Duyệt {items.Count} bài đạt từ {BulkApprovePoints} điểm và không có cảnh báo nào, không cần đọc từng bài?"))
        {
            return;
        }

        var approved = 0;
        foreach (var item in items)
        {
            if (!await TryDecideAsync(id, item, ReviewDecision.Approved, null))
            {
                break;
            }

            approved++;
        }

        ApplyFilter();
        UpdateSummary();
        Notice = $"Đã duyệt {approved} bài.";
    }

    private bool CanEdit() => Selected is { HasContent: true, Status: ArticleStatus.Done or ArticleStatus.Failed } && SelectedVersion is not null && !IsEditing;

    /// <summary>Sửa bản đang đọc; đọc bản cũ rồi sửa cũng được, bản lưu ra luôn là bản mới nhất.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Edit()
    {
        var article = SelectedVersion!.Article;
        _edit = (Selected!.Job.Key, article with { Number = Selected.Current!.Number });
        (EditTitle, EditMeta, EditBody) = (article.Title ?? "", article.Meta ?? "", article.Body);
        IsEditing = true;
        NotifyState();
    }

    private bool CanSaveEdit() => IsEditing && !string.IsNullOrWhiteSpace(EditBody);

    [RelayCommand(CanExecute = nameof(CanSaveEdit))]
    private async Task SaveEditAsync()
    {
        ErrorText = null;
        if (_edit is not { } edit || _campaignId is not { } id)
        {
            return;
        }

        try
        {
            if (await reviews.EditAsync(id, edit.Key, edit.Original, EditTitle, EditMeta, EditBody, CancellationToken.None) is null)
            {
                ErrorText = "Bài vừa có bản mới hơn hoặc đang được viết nên chưa lưu được. Hãy chép phần đã sửa ra, bấm Hủy sửa rồi sửa trên bản mới.";
                return;
            }

            EndEdit();
            await LoadAsync();
            Notice = "Đã lưu bản sửa. Bài đang chờ duyệt.";
        }
        catch (Exception ex)
        {
            ErrorText = $"Không lưu được bản sửa: {ex.Message}";
        }
    }

    [RelayCommand]
    private void CancelEdit()
    {
        if (!HasUnsavedEdit || dialogs.Confirm("Bỏ phần đang sửa?"))
        {
            EndEdit();
        }
    }

    private void EndEdit()
    {
        _edit = null;
        IsEditing = false;
        NotifyState();
    }
}
