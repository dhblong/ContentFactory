using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Markup;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Những gì tab "Bài đã viết" cần từ chiến dịch đang mở.</summary>
/// <param name="SaveChangesAsync">Lưu thay đổi trên form; tự báo lỗi và trả về false khi không lưu được.</param>
/// <param name="ChangeStateAsync">Đổi trạng thái một chiến dịch, kể cả khi nó không còn mở; trả về thông báo lỗi hoặc null.</param>
public sealed record WritingHost(
    Func<PromptSource?> Source, Func<CampaignState?> State, Func<Task<bool>> SaveChangesAsync, Func<Guid, CampaignAction, Task<string?>> ChangeStateAsync);

public enum WrittenFilter
{
    All,
    NeedsLook,
    Failed,
    Done,
    NotDone,
    ToReview,
    Returned,
    Approved,
}

/// <summary>Tab "Bài đã viết": viết thử, viết hàng loạt, theo dõi và đọc bài. Lần chạy vẫn tiếp tục khi mở chiến dịch khác.</summary>
public sealed partial class WrittenArticlesViewModel(
    IArticleWritingService writing, IArticleReviewService reviews, ArticlePromptComposer composer, IMarkupConverter markup, IKeepAwake keepAwake, IDialogService dialogs, WritingHost host) : ObservableObject
{
    private const int TrialSize = 5;

    private int _load;
    private Guid? _campaignId;
    private Guid? _runningId;
    private WritingState _state = new([], WritingSpend.None, WritingSettings.Default);
    private CancellationTokenSource _pause = new();
    private CancellationTokenSource _stop = new();
    private Dictionary<ArticleKey, WrittenItemViewModel> _byKey = [];
    private string? _savedAiName;
    private bool _capInUsd = true;

    /// <summary>Mở Cài đặt ở tab đã cho; do MainViewModel gán.</summary>
    public Action<int>? SettingsOpener { get; set; }

    /// <summary>Lần chạy gần nhất, xong khi trạng thái chiến dịch cũng đã đổi.</summary>
    public Task Run { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<WrittenItemViewModel> Items { get; private set; } = [];

    public ObservableCollection<WrittenItemViewModel> VisibleItems { get; } = [];

    public IReadOnlyList<KeyValuePair<WrittenFilter, string>> FilterOptions { get; } =
    [
        new(WrittenFilter.All, "Tất cả bài"),
        new(WrittenFilter.NeedsLook, "Cần xem"),
        new(WrittenFilter.Failed, "Lỗi"),
        new(WrittenFilter.Done, "Đã có nội dung"),
        new(WrittenFilter.NotDone, "Chưa viết"),
        new(WrittenFilter.ToReview, "Chờ duyệt, bài cần xem trước"),
        new(WrittenFilter.Returned, "Bị trả lại"),
        new(WrittenFilter.Approved, "Đã duyệt"),
    ];

    [ObservableProperty]
    public partial WrittenFilter Filter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(RewriteCommand))]
    public partial WrittenItemViewModel? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    [ObservableProperty]
    public partial IReadOnlyList<WrittenVersionOption> Versions { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReadingText), nameof(ReadingInfo))]
    [NotifyCanExecuteChangedFor(nameof(CopyMarkdownCommand), nameof(CopyHtmlCommand))]
    public partial WrittenVersionOption? SelectedVersion { get; set; }

    [ObservableProperty]
    public partial bool HasManyVersions { get; private set; }

    public string? ReadingText => SelectedVersion?.Article.Markdown;

    public string? ReadingInfo => SelectedVersion is { } version ? WrittenItemViewModel.Describe(version.Article) : null;

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CapLabel))]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    [ObservableProperty]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    public partial string ParallelText { get; set; } = WritingSettings.DefaultParallel.ToString(CultureInfo.InvariantCulture);

    [ObservableProperty]
    public partial string CapText { get; set; } = string.Empty;

    /// <summary>Có giá thì đặt trần bằng tiền, chưa có giá thì bằng token.</summary>
    public string CapLabel => SelectedAiModel is { HasPrice: false } ? "Trần chi phí (token)" : "Trần chi phí (USD)";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsShownRunning))]
    public partial bool IsRunning { get; private set; }

    public bool IsIdle => !IsRunning;

    /// <summary>Chiến dịch đang mở chính là chiến dịch đang được viết.</summary>
    public bool IsShownRunning => IsRunning && _runningId == _campaignId;

    [ObservableProperty]
    public partial bool IsStopping { get; private set; }

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string EstimateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial int DoneCount { get; private set; }

    [ObservableProperty]
    public partial int TotalCount { get; private set; }

    [ObservableProperty]
    public partial string? Warning { get; private set; }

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

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial string TrialText { get; private set; } = "Viết thử";

    [ObservableProperty]
    public partial string RetryText { get; private set; } = "Viết lại bài lỗi";

    public bool CanChooseTrial => host.State() == CampaignState.Draft;

    public bool IsFullRunVisible => host.State() is not (CampaignState.Paused or CampaignState.Completed or CampaignState.Cancelled);

    public bool IsResumeVisible => host.State() is CampaignState.Paused;

    partial void OnFilterChanged(WrittenFilter value) => ApplyFilter();

    partial void OnSelectedAiModelChanged(AiModelChoice? value)
    {
        // Danh sách AI được nạp lại thì lựa chọn tạm thời là null; chỉ đổi đơn vị mới phải bỏ số đã gõ.
        if (value is not null)
        {
            if (value.HasPrice != _capInUsd)
            {
                _capInUsd = value.HasPrice;
                CapText = CapFrom(_state.Settings, value);
            }
        }

        UpdateSummary();
    }

    partial void OnSelectedChanged(WrittenItemViewModel? value)
    {
        ReturnNote = string.Empty;
        ShowVersions(value);
    }

    partial void OnSelectedVersionChanged(WrittenVersionOption? value) => NotifyReviewCommands();

    /// <summary>Ghép prompt hiện tại và đọc các bài đã viết của chiến dịch đang mở.</summary>
    public async Task LoadAsync()
    {
        var load = ++_load;
        if (host.Source() is not { } campaign)
        {
            Reset();
            return;
        }

        try
        {
            var opened = _campaignId != campaign.CampaignId;
            var composed = await composer.ComposeAsync(campaign);
            var state = await writing.GetAsync(campaign.CampaignId, CancellationToken.None);
            var notes = await Task.Run(() => writing.Check(state.Articles));
            if (load != _load)
            {
                return;
            }

            _campaignId = campaign.CampaignId;
            _state = state;
            _guide = StyleReviewText.ToGuide(composed.Guide);
            if (opened)
            {
                _reviewErrors.Clear();
                ThresholdText = state.Review.Threshold.ToString(CultureInfo.InvariantCulture);
                ReviewAfterWriting = state.Review.AfterWriting;
            }

            var social = campaign.Details.ContentType == CampaignContentType.Social;
            var records = state.Articles.ToDictionary(a => a.Job.Key);
            var checkedKeys = Items.Where(i => i.IsTrial).Select(i => i.Job.Key).ToHashSet();
            var selected = Selected?.Job.Key;
            Items =
            [
                .. composed.Items.Select(p =>
                {
                    var key = new ArticleKey(p.Article.Id, p.Variant);
                    var plan = p.Article.Plan;
                    var job = new ArticleJob(key, ((p.Article.Number - 1) * p.Variants) + p.Variant, p.System, p.User, plan?.MainKeyword, p.WordCount, social);
                    return new WrittenItemViewModel(job, p.Label, p.FileName, records.GetValueOrDefault(key)) 
                    {
                        Notes = notes.GetValueOrDefault(key, []),
                        GuideHash = _guide?.Hash,
                        Threshold = Math.Max(Threshold, 0),
                        ReviewError = _reviewErrors.GetValueOrDefault(key),
                    };
                }),
            ];
            _byKey = Items.ToDictionary(i => i.Job.Key);
            ChooseTrial(opened ? [] : checkedKeys, campaign);
            foreach (var item in Items)
            {
                item.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(WrittenItemViewModel.IsTrial))
                    {
                        UpdateSummary();
                    }
                };
            }

            if (opened)
            {
                Notice = null;
                ErrorText = null;
                ParallelText = state.Settings.Parallel.ToString(CultureInfo.InvariantCulture);
                _savedAiName = state.Settings.AiName;
                _savedReviewAiName = state.Review.AiName;
                SelectedReviewModel = null;
                RefreshAiModels();
                CapText = CapFrom(state.Settings, SelectedAiModel);
            }
            else if (AiModels.Count == 0)
            {
                RefreshAiModels();
            }

            Warning = composed.Error ?? composed.Warning;
            ApplyFilter();
            Selected = selected is { } previous && _byKey.TryGetValue(previous, out var same) ? same : VisibleItems.FirstOrDefault(i => i.HasContent) ?? VisibleItems.FirstOrDefault();
            UpdateSummary();
            OnPropertyChanged(nameof(IsShownRunning));
            NotifyState();
            await RecoverAsync(campaign.CampaignId);
        }
        catch (Exception ex) when (load == _load)
        {
            ErrorText = $"Không tải được bài đã viết: {ex.Message}";
        }
    }

    /// <summary>Chiến dịch ghi "Đang chạy" nhưng không còn cửa sổ nào viết: app đã tắt giữa chừng.</summary>
    private async Task RecoverAsync(Guid id)
    {
        if (host.State() != CampaignState.Running || _runningId == id)
        {
            return;
        }

        if (await writing.IsBeingWrittenAsync(id, CancellationToken.None))
        {
            ErrorText = "Chiến dịch đang được viết ở cửa sổ khác, hoặc app vừa tắt đột ngột. Nếu là app vừa tắt, chờ khoảng 2 phút rồi bấm Tải lại.";
            return;
        }

        ErrorText = await host.ChangeStateAsync(id, CampaignAction.Pause);
        Notice = "App đã tắt khi đang viết. Các bài viết dở về trạng thái chờ; bấm Chạy tiếp để viết nốt.";
    }

    public void RefreshAiModels()
    {
        var previous = SelectedAiModel?.Name ?? _savedAiName;
        _savedReviewAiName = SelectedReviewModel?.Name ?? _savedReviewAiName;
        var models = writing.ListAiModels();
        AiModels.Clear();
        foreach (var model in models)
        {
            AiModels.Add(model);
        }

        SelectedAiModel = AiModels.FirstOrDefault(m => m.Name == previous) ?? AiModels.FirstOrDefault(m => m.IsDefault) ?? AiModels.FirstOrDefault();
        RefreshReviewModels();
        HasAiModels = AiModels.Count > 0;
        NotifyState();
    }

    /// <summary>Không còn chiến dịch nào mở. Lần chạy, nếu có, vẫn tiếp tục.</summary>
    public void Reset()
    {
        _load++;
        _campaignId = null;
        _state = new WritingState([], WritingSpend.None, WritingSettings.Default);
        Items = [];
        _byKey = [];
        _guide = null;
        EndEdit();
        VisibleItems.Clear();
        Selected = null;
        SelectedAiModel = null;
        SelectedReviewModel = null;
        Warning = null;
        ErrorText = null;
        Notice = null;
        UpdateSummary();
        OnPropertyChanged(nameof(IsShownRunning));
        NotifyState();
    }

    /// <summary>Gọi khi trạng thái chiến dịch hoặc lần chạy thay đổi.</summary>
    public void NotifyState()
    {
        OnPropertyChanged(nameof(CanChooseTrial));
        OnPropertyChanged(nameof(IsFullRunVisible));
        OnPropertyChanged(nameof(IsResumeVisible));
        TrialCommand.NotifyCanExecuteChanged();
        WriteAllCommand.NotifyCanExecuteChanged();
        ResumeCommand.NotifyCanExecuteChanged();
        RetryFailedCommand.NotifyCanExecuteChanged();
        RewriteCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        ExportMarkdownCommand.NotifyCanExecuteChanged();
        ExportHtmlCommand.NotifyCanExecuteChanged();
        NotifyReviewCommands();
    }

    public bool IsWriting(Guid campaignId) => IsRunning && _runningId == campaignId;

    /// <summary>Dừng ngay và chờ tới khi bài đang dở đã về trạng thái chờ.</summary>
    public async Task StopAndWaitAsync()
    {
        if (IsRunning)
        {
            Stop();
            await Run;
        }
    }

    private bool CanStart() => IsIdle && !IsEditing && Items.Count > 0 && SelectedAiModel is not null && host.State() is not (null or CampaignState.Cancelled or CampaignState.Running);

    private bool CanTrial() => CanStart() && CanChooseTrial && Items.Any(i => i.IsTrial);

    /// <summary>Lưu thay đổi trên form rồi ghép lại prompt, để bài viết ra đúng với những gì đang hiện.</summary>
    private async Task<bool> PrepareAsync()
    {
        if (!await host.SaveChangesAsync())
        {
            return false;
        }

        await LoadAsync();
        return Items.Count > 0 && ErrorText is null;
    }

    [RelayCommand(CanExecute = nameof(CanTrial))]
    private async Task TrialAsync()
    {
        ErrorText = null;
        if (ReadSettings() is { } settings && await PrepareAsync())
        {
            Start([.. Items.Where(i => i.IsTrial)], settings, changesState: false);
        }
    }

    private bool CanWriteAll() => CanStart() && host.State() == CampaignState.Ready;

    [RelayCommand(CanExecute = nameof(CanWriteAll))]
    private async Task WriteAllAsync()
    {
        ErrorText = null;
        if (ReadSettings() is not { } settings || !await PrepareAsync())
        {
            return;
        }

        var items = Items.Where(i => !i.HasContent || i.Status is ArticleStatus.Waiting).ToList();
        var changed = Items.Where(i => i.IsPromptChanged && i.Status is not ArticleStatus.Waiting).ToList();
        if (changed.Count > 0 && dialogs.Confirm($"{changed.Count} bài đã viết nhưng prompt đã đổi sau đó. Viết lại cả các bài này? Bấm Hủy để giữ nguyên chúng."))
        {
            items = [.. Items.Where(i => items.Contains(i) || changed.Contains(i))];
        }

        if (items.Count == 0)
        {
            Notice = "Mọi bài đều đã có nội dung.";
            return;
        }

        var model = SelectedAiModel!;
        var estimate = writing.Estimate(_state, Jobs(items), model);
        var vi = KeywordRowViewModel.Vietnamese;
        var message = string.Create(vi, $"Viết {items.Count:N0} bài bằng {model.Name}?\n\nƯớc tính: {Describe(estimate)}\nĐã dùng: {Describe(_state.Spend)}\nMức trần: ")
            + DescribeCap(settings)
            + (Items.Any(i => i.HasContent) ? "" : "\n\nBạn chưa viết thử bài nào. Nên viết thử vài bài trước để xem có ưng không.");
        if (!dialogs.Confirm(message) || _campaignId is not { } id || !IsIdle)
        {
            return;
        }

        ErrorText = await host.ChangeStateAsync(id, CampaignAction.Start);
        if (ErrorText is null)
        {
            Start(items, settings, changesState: true);
        }
    }

    private bool CanResume() => CanStart() && IsResumeVisible;

    [RelayCommand(CanExecute = nameof(CanResume))]
    private async Task ResumeAsync()
    {
        ErrorText = null;
        if (ReadSettings() is not { } settings || !await PrepareAsync() || _campaignId is not { } id)
        {
            return;
        }

        var items = Items.Where(i => i.Status is ArticleStatus.Waiting || (i.Status is null && !i.HasContent)).ToList();
        ErrorText = await host.ChangeStateAsync(id, CampaignAction.Resume);
        if (ErrorText is null)
        {
            Start(items, settings, changesState: true);
        }
    }

    private List<WrittenItemViewModel> FailedItems() =>
        [.. Items.Where(i => i.IsFailed || (i.Status == ArticleStatus.Waiting && host.State() is CampaignState.Completed))];

    private bool CanRetryFailed() => CanStart() && FailedItems().Count > 0;

    [RelayCommand(CanExecute = nameof(CanRetryFailed))]
    private async Task RetryFailedAsync()
    {
        ErrorText = null;
        if (ReadSettings() is { } settings && await PrepareAsync() && FailedItems() is { Count: > 0 } items)
        {
            Start(items, settings, changesState: false);
        }
    }

    private bool CanRewrite() => CanStart() && Selected is not null;

    [RelayCommand(CanExecute = nameof(CanRewrite))]
    private async Task RewriteAsync()
    {
        ErrorText = null;
        var key = Selected!.Job.Key;
        if (ReadSettings() is { } settings && await PrepareAsync() && _byKey.TryGetValue(key, out var item))
        {
            Start([item], settings, changesState: false);
        }
    }

    private bool CanPause() => IsRunning && !IsStopping;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        _pause.Cancel();
        IsStopping = true;
        Notice = "Đang viết nốt các bài dở rồi tạm dừng…";
        NotifyState();
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop()
    {
        _stop.Cancel();
        IsStopping = true;
        Notice = "Đang dừng…";
        NotifyState();
    }

    [RelayCommand]
    private void OpenSettings() => SettingsOpener?.Invoke(SettingsViewModel.AiTab);

    private sealed record RunResult(WritingEnded End, string? Error, string Done);

    private void Start(List<WrittenItemViewModel> items, WritingSettings settings, bool changesState)
    {
        var (jobs, model, guide, reviewer) = (Jobs(items), SelectedAiModel!, _guide, SelectedReviewModel);
        var review = new ReviewSettings(reviewer?.Name, Math.Max(Threshold, 0), ReviewAfterWriting);
        Begin(async id =>
        {
            await reviews.SaveSettingsAsync(id, review, CancellationToken.None);
            var end = await ConsumeAsync(id, writing.WriteAsync(id, jobs, model, settings, _pause.Token, _stop.Token));
            var error = changesState ? await FinishCampaignAsync(id, jobs) : null;
            if (!review.AfterWriting || end.End != WritingEnd.Finished || guide is null || reviewer is null)
            {
                return new RunResult(end, error, "Đã viết xong.");
            }

            var keys = jobs.Select(j => j.Key).ToHashSet();
            List<ArticleRecord> written = [.. (await writing.GetAsync(id, CancellationToken.None)).Articles.Where(a => keys.Contains(a.Job.Key) && reviews.NeedsReview(a, review.Threshold))];
            if (written.Count > 0)
            {
                end = await ConsumeAsync(id, reviews.ReviewAsync(id, written, guide, reviewer, settings, review, false, _pause.Token, _stop.Token));
            }

            return new RunResult(end, error, "Đã viết và chấm xong.");
        });
    }

    private void Begin(Func<Guid, Task<RunResult>> work)
    {
        // Hộp thoại và lần lưu trước đó có thể chờ lâu: kiểm tra lại để không chạy hai lần cùng lúc.
        if (!IsIdle || _campaignId is not { } id)
        {
            return;
        }

        _pause = new CancellationTokenSource();
        _stop = new CancellationTokenSource();
        _runningId = id;
        IsStopping = false;
        IsRunning = true;
        Notice = null;
        NotifyState();
        Run = RunAsync(id, work);
    }

    private async Task RunAsync(Guid id, Func<Guid, Task<RunResult>> work)
    {
        RunResult result;
        keepAwake.Set(true);
        try
        {
            result = await work(id);
        }
        catch (Exception ex)
        {
            result = new RunResult(new WritingEnded(WritingEnd.Halted, ex.Message), null, "");
        }
        finally
        {
            keepAwake.Set(false);
        }

        _runningId = null;
        IsRunning = false;
        IsStopping = false;
        var message = result.End.Message ?? result.Error;
        if (_campaignId == id)
        {
            await LoadAsync();
            var incomplete = FailedItems().Count is > 0 and var failed ? $"Đã chạy xong, còn {failed} bài lỗi."
                : _reviewErrors.Count > 0 ? $"Đã chạy xong, còn {_reviewErrors.Count} bài AI chưa làm được."
                : null;
            Notice = result.End.End switch
            {
                WritingEnd.Finished => incomplete ?? result.Done,
                WritingEnd.Paused => "Đã tạm dừng.",
                _ => null,
            };
            ErrorText = message;
            if (message is null && result.End.End == WritingEnd.Finished && incomplete is not null)
            {
                dialogs.ShowError(incomplete);
            }
        }
        else if (message is not null)
        {
            dialogs.ShowError(message);
        }

        NotifyState();
    }

    /// <summary>Đọc hết sự kiện của một lần chạy; chỉ cập nhật màn hình khi chiến dịch đó đang mở.</summary>
    private async Task<WritingEnded> ConsumeAsync(Guid id, IAsyncEnumerable<WritingEvent> events)
    {
        var end = new WritingEnded(WritingEnd.Halted, null);
        string? retryNotice = null;
        await foreach (var item in events)
        {
            // AI đã trả lời lại (hoặc bài đó đã dừng hẳn): bỏ câu "tự thử lại", nhưng không đụng tới thông báo khác.
            if (retryNotice is not null && Notice == retryNotice
                && item is (ArticleChanged { Article.Status: ArticleStatus.Done or ArticleStatus.Failed } or ReviewProgress { Activity: null }))
            {
                Notice = null;
            }

            switch (item)
            {
                case WritingEnded ended:
                    end = ended;
                    break;
                case WritingRetry retry when _campaignId == id && !IsStopping:
                    var isFirst = retryNotice is null;
                    retryNotice = $"{retry.Error} App tự thử lại sau {Math.Ceiling(retry.Delay.TotalSeconds):0} giây.";
                    Notice = retryNotice;
                    if (isFirst)
                    {
                        dialogs.ShowError(retryNotice);
                    }

                    break;
                case ArticleChanged change when _campaignId == id:
                    Apply(change);
                    break;
                case ReviewProgress progress when _campaignId == id:
                    Apply(progress);
                    break;
            }
        }

        return end;
    }

    private async Task<string?> FinishCampaignAsync(Guid id, List<ArticleJob> jobs)
    {
        try
        {
            var statuses = (await writing.GetAsync(id, CancellationToken.None)).Articles.ToDictionary(a => a.Job.Key, a => a.Status);
            var left = jobs.Any(j => statuses.GetValueOrDefault(j.Key, ArticleStatus.Done) is ArticleStatus.Waiting or ArticleStatus.Writing);
            return await host.ChangeStateAsync(id, left ? CampaignAction.Pause : CampaignAction.Complete);
        }
        catch (Exception ex)
        {
            return $"Không cập nhật được trạng thái chiến dịch: {ex.Message}";
        }
    }

    private void Apply(ArticleChanged change)
    {
        _state = _state with { Spend = change.Spend };
        if (_byKey.TryGetValue(change.Article.Job.Key, out var item))
        {
            var wasShown = Matches(item);
            var number = item.Current?.Number;
            item.Record = change.Article;
            if (change.Article.Status == ArticleStatus.Done)
            {
                item.Notes = writing.Check([change.Article]).GetValueOrDefault(change.Article.Job.Key, []);
                if (Selected == item && item.Current?.Number != number)
                {
                    ShowVersions(item);
                }
            }

            if (Matches(item) != wasShown)
            {
                ApplyFilter();
            }
        }

        UpdateSummary();
    }

    private void Apply(ReviewProgress progress)
    {
        _state = _state with { Spend = progress.Spend };
        if (progress.Error is not null)
        {
            _reviewErrors[progress.Key] = progress.Error;
        }

        if (_byKey.TryGetValue(progress.Key, out var item))
        {
            item.Activity = progress.Activity;
            item.ReviewError = progress.Error;
        }

        UpdateSummary();
    }

    private static List<ArticleJob> Jobs(IEnumerable<WrittenItemViewModel> items) => [.. items.Select(i => i.Job)];

    /// <summary>Chọn sẵn vài bài khác mục đích tìm kiếm; lần mở sau chọn lại đúng những bài đã viết thử.</summary>
    private void ChooseTrial(HashSet<ArticleKey> previous, PromptSource campaign)
    {
        var first = Items.Where(i => i.Job.Key.Variant == 0).ToList();
        var chosen = Items.Where(i => previous.Contains(i.Job.Key)).ToList();
        if (chosen.Count == 0)
        {
            chosen = [.. Items.Where(i => i.Record is not null).Take(TrialSize)];
        }

        if (chosen.Count == 0)
        {
            var intents = campaign.Articles.ToDictionary(a => a.Id, a => a.Plan?.Intent);
            chosen = [.. first.GroupBy(i => intents.GetValueOrDefault(i.Job.Key.TopicId)).SelectMany(g => g.Select((item, order) => (item, order))).OrderBy(x => x.order).Take(TrialSize).Select(x => x.item)];
        }

        chosen.ForEach(i => i.IsTrial = true);
    }

    private bool Matches(WrittenItemViewModel item) => Filter switch
    {
        WrittenFilter.NeedsLook => item.NeedsLook,
        WrittenFilter.Failed => item.IsFailed,
        WrittenFilter.Done => item.HasContent,
        WrittenFilter.NotDone => !item.HasContent,
        WrittenFilter.ToReview => item.IsPending,
        WrittenFilter.Returned => item.Review.Decision == ReviewDecision.Returned,
        WrittenFilter.Approved => item.Review.Decision == ReviewDecision.Approved,
        _ => true,
    };

    private void ApplyFilter()
    {
        var selected = Selected;
        VisibleItems.Clear();
        var shown = Items.Where(Matches);
        foreach (var item in Filter == WrittenFilter.ToReview ? shown.OrderBy(i => i.Priority).ThenBy(i => i.Review.Score?.Points ?? -1) : shown)
        {
            VisibleItems.Add(item);
        }

        // Danh sách trên màn hình bỏ lựa chọn khi được dựng lại.
        Selected = selected is not null && VisibleItems.Contains(selected) ? selected : null;
    }

    private void UpdateSummary()
    {
        var vi = KeywordRowViewModel.Vietnamese;
        TotalCount = Items.Count;
        DoneCount = Items.Count(i => i.HasContent);
        var failed = Items.Count(i => i.IsFailed);
        var writingNow = Items.Count(i => i.Status == ArticleStatus.Writing);
        ProgressText = string.Create(vi, $"{DoneCount:N0}/{TotalCount:N0} bài có nội dung")
            + (writingNow > 0 ? $" · đang viết {writingNow}" : "")
            + (failed > 0 ? string.Create(vi, $" · lỗi {failed:N0}") : "")
            + $" · đã dùng {Describe(_state.Spend)}";
        var trial = Items.Count(i => i.IsTrial);
        TrialText = trial == 0 ? "Viết thử" : $"Viết thử {trial} bài";
        var retry = FailedItems().Count;
        RetryText = retry == 0 ? "Viết lại bài lỗi" : $"Viết lại {retry} bài lỗi";
        var rest = Items.Where(i => !i.HasContent).ToList();
        EstimateText = rest.Count == 0 || SelectedAiModel is not { } model
            ? string.Empty
            : string.Create(vi, $"Còn {rest.Count:N0} bài, ước tính {Describe(writing.Estimate(_state, Jobs(rest), model))}")
                + (model.HasPrice ? "" : ". Nhập giá token trong Cài đặt → AI để thấy số tiền");
        TrialCommand.NotifyCanExecuteChanged();
        RetryFailedCommand.NotifyCanExecuteChanged();
        ExportMarkdownCommand.NotifyCanExecuteChanged();
        ExportHtmlCommand.NotifyCanExecuteChanged();
        UpdateReviewSummary();
    }

    private static string Describe(WritingEstimate estimate) => string.Create(
        KeywordRowViewModel.Vietnamese, $"khoảng {estimate.Tokens:N0} token{(estimate.Usd is { } usd ? string.Create(KeywordRowViewModel.Vietnamese, $", {usd:0.00##} USD") : "")}");

    private static string DescribeCap(WritingSettings settings) =>
        settings.CapUsd is { } usd ? string.Create(KeywordRowViewModel.Vietnamese, $"{usd:0.##} USD")
        : settings.CapTokens is { } tokens ? string.Create(KeywordRowViewModel.Vietnamese, $"{tokens:N0} token")
        : "không đặt";

    private static string Describe(WritingSpend spend)
    {
        var vi = KeywordRowViewModel.Vietnamese;
        return string.Create(vi, $"{spend.Tokens:N0} token")
            + (spend.Usd > 0 ? string.Create(vi, $", {spend.Usd:0.00##} USD") : "")
            + (spend.UnpricedTokens > 0 && spend.Usd > 0 ? string.Create(vi, $" (chưa tính {spend.UnpricedTokens:N0} token viết khi chưa nhập giá)") : "");
    }

    /// <returns>Null khi ô nhập sai, đã báo lý do.</returns>
    private WritingSettings? ReadSettings()
    {
        if (!int.TryParse(ParallelText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var parallel) || parallel is < 1 or > WritingSettings.MaxParallel)
        {
            ErrorText = $"Số bài viết cùng lúc phải từ 1 đến {WritingSettings.MaxParallel}.";
            return null;
        }

        var text = CapText.Trim();
        if (SelectedAiModel is not { } model || text.Length == 0)
        {
            return new WritingSettings(null, parallel, null, null);
        }

        if (model.HasPrice)
        {
            if (decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var usd) && usd is > 0 and < 1_000_000)
            {
                return new WritingSettings(null, parallel, usd, null);
            }

            ErrorText = "Trần chi phí phải là số USD lớn hơn 0, ví dụ 2,5. Để trống nếu không đặt trần.";
            return null;
        }

        if (long.TryParse(text.Replace(".", "").Replace(",", "").Replace(" ", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var tokens) && tokens > 0)
        {
            return new WritingSettings(null, parallel, null, tokens);
        }

        ErrorText = "Trần chi phí phải là số token lớn hơn 0, ví dụ 500.000. Để trống nếu không đặt trần.";
        return null;
    }

    private static string CapFrom(WritingSettings settings, AiModelChoice? model)
    {
        var vi = KeywordRowViewModel.Vietnamese;
        return model is { HasPrice: false }
            ? settings.CapTokens is { } tokens ? tokens.ToString("N0", vi) : string.Empty
            : settings.CapUsd is { } usd ? usd.ToString("0.####", vi) : string.Empty;
    }

    private async void ShowVersions(WrittenItemViewModel? item)
    {
        Versions = item?.Current is { } current ? [WrittenVersionOption.From(current, current.Number)] : [];
        SelectedVersion = Versions.Count > 0 ? Versions[0] : null;
        HasManyVersions = false;
        if (item?.Current is not { } used || (used.Number == 1 && !item.Review.AutoRevised) || _campaignId is not { } id)
        {
            return;
        }

        try
        {
            var all = await writing.ListVersionsAsync(id, item.Job.Key, CancellationToken.None);
            if (Selected == item && all.Count > 1)
            {
                Versions = [.. all.Select(a => WrittenVersionOption.From(a, used.Number))];
                SelectedVersion = Versions.FirstOrDefault(v => v.Article.Number == used.Number) ?? Versions[0];
                HasManyVersions = true;
            }
        }
        catch (Exception ex)
        {
            ErrorText = $"Không đọc được các bản cũ: {ex.Message}";
        }
    }

    private bool CanCopy() => SelectedVersion is not null;

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void CopyMarkdown()
    {
        if (dialogs.CopyText(SelectedVersion!.Article.Markdown))
        {
            Notice = "Đã chép bài dạng Markdown.";
        }
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void CopyHtml()
    {
        if (dialogs.CopyText(markup.ToHtml(WithTitle(SelectedVersion!.Article))))
        {
            Notice = "Đã chép bài dạng HTML.";
        }
    }

    private List<WrittenItemViewModel> ToExport() => [.. Items.Where(i => i.HasContent && (!ExportOnlyApproved || i.Review.Decision == ReviewDecision.Approved))];

    private bool CanExport() => ToExport().Count > 0;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportMarkdownAsync() => ExportAsync(".md", a => a.Markdown);

    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportHtmlAsync() => ExportAsync(".html", Page);

    private async Task ExportAsync(string extension, Func<WrittenArticle, string> text)
    {
        var files = ToExport().Select(i => (i.FileName + extension, (Func<string>)(() => text(i.Current!)))).ToList();
        Notice = await FolderExport.WriteAsync(dialogs, files) ?? Notice;
    }

    private static string WithTitle(WrittenArticle article) => article.Title is null ? article.Body : $"# {article.Title}\n\n{article.Body}";

    private string Page(WrittenArticle article) =>
        $"""
        <!DOCTYPE html>
        <html>
        <head>
        <meta charset="utf-8">
        <title>{WebUtility.HtmlEncode(article.Title)}</title>
        <meta name="description" content="{WebUtility.HtmlEncode(article.Meta)}">
        </head>
        <body>
        {markup.ToHtml(WithTitle(article))}
        </body>
        </html>
        """;
}
