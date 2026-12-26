using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Những gì khung chia bài cần từ chiến dịch đang mở.</summary>
/// <param name="SaveAsync">Lưu bài vào chiến dịch; tự báo lỗi và trả về false khi không lưu được.</param>
/// <param name="TitleStyle">Quy tắc văn phong cho tiêu đề gợi ý; trống khi chưa có.</param>
public sealed record ArticlePlanHost(
    Func<Guid?> CampaignId,
    Func<string> CampaignName,
    Func<bool> CanEdit,
    Func<IReadOnlyList<TopicItemViewModel>> Articles,
    Func<IReadOnlyList<ArticleInput>, Task<bool>> SaveAsync,
    Func<CancellationToken, Task<string>> TitleStyle);

/// <summary>"Chia thành bài viết": AI chia từ khóa của một nhóm → người dùng sửa → lưu vào chiến dịch. Trước khi bấm Lưu không ghi gì.</summary>
public sealed partial class ArticlePlanViewModel(
    IArticlePlanningService planner, IKeywordService keywords, ICampaignService campaigns, IDialogService dialogs, ArticlePlanHost host) : ObservableObject
{
    private readonly ArticleDraftViewModel _unassigned = ArticleDraftViewModel.NewUnassigned();
    private IReadOnlyList<KeywordDto> _bank = [];
    private Dictionary<string, string> _used = [];
    private CancellationTokenSource? _cancel;
    private int _session;
    private int _load;

    /// <summary>Mở Cài đặt ở tab đã cho; do MainViewModel gán.</summary>
    public Action<int>? SettingsOpener { get; set; }

    public ObservableCollection<KeywordGroupDto> Groups { get; } = [];

    [ObservableProperty]
    public partial KeywordGroupDto? SelectedGroup { get; set; }

    [ObservableProperty]
    public partial bool HasNoGroups { get; private set; }

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlanCommand), nameof(ReplanCommand))]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    [ObservableProperty]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    public partial bool ShowAiSelector { get; private set; }

    [ObservableProperty]
    public partial string ScopeText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasUnsavedWork))]
    [NotifyCanExecuteChangedFor(nameof(PlanCommand), nameof(ReplanCommand), nameof(MoveWordsCommand), nameof(MergeCommand), nameof(SaveCommand), nameof(DiscardCommand))]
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

    /// <summary>Các bài đề xuất; mục "Chưa xếp được" đứng cuối khi có từ.</summary>
    public ObservableCollection<ArticleDraftViewModel> Drafts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStart), nameof(HasUnsavedWork))]
    public partial bool HasDrafts { get; private set; }

    public bool IsStart => !HasDrafts;

    /// <summary>Kết quả AI chưa lưu, hoặc AI đang chạy.</summary>
    public bool HasUnsavedWork => HasDrafts || IsBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveWordsCommand), nameof(MergeCommand))]
    public partial ArticleDraftViewModel? SelectedDraft { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<MoveTarget> MoveTargets { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveWordsCommand), nameof(MergeCommand))]
    public partial MoveTarget? SelectedMoveTarget { get; set; }

    [ObservableProperty]
    public partial bool HasUnassigned { get; private set; }

    [ObservableProperty]
    public partial string SaveText { get; private set; } = string.Empty;

    public IReadOnlyList<KeyValuePair<CampaignArticleIntent, string>> IntentOptions => DisplayNames.IntentOptions;

    partial void OnSelectedGroupChanged(KeywordGroupDto? value) => UpdateScope();

    partial void OnSelectedDraftChanged(ArticleDraftViewModel? value) => UpdateMoveTargets();

    /// <summary>Nạp nhóm và từ khóa; chưa chọn nhóm nào thì chọn nhóm trùng tên chiến dịch.</summary>
    public async Task LoadAsync()
    {
        var load = ++_load;
        RefreshAiModels();
        try
        {
            var groups = await keywords.ListGroupsAsync(CancellationToken.None);
            var bank = await keywords.ListAsync(CancellationToken.None);
            if (load != _load)
            {
                return;
            }

            var selected = SelectedGroup?.Id;
            _bank = bank;
            Groups.Clear();
            foreach (var group in groups)
            {
                Groups.Add(group);
            }

            HasNoGroups = Groups.Count == 0;
            SelectedGroup = Groups.FirstOrDefault(g => g.Id == selected)
                ?? Groups.FirstOrDefault(g => KeywordInput.Key(g.Name) == KeywordInput.Key(host.CampaignName()));
            UpdateScope();
        }
        catch (Exception ex)
        {
            ErrorText = $"Không tải được từ khóa: {ex.Message}";
        }
    }

    public void RefreshAiModels()
    {
        var previous = SelectedAiModel;
        AiModels.Clear();
        foreach (var model in planner.ListAiModels())
        {
            AiModels.Add(model);
        }

        SelectedAiModel = AiModels.FirstOrDefault(m => m == previous) ?? AiModels.FirstOrDefault(m => m.IsDefault) ?? AiModels.FirstOrDefault();
        HasAiModels = AiModels.Count > 0;
        ShowAiSelector = AiModels.Count > 1;
    }

    /// <summary>Chiến dịch khác được mở: dừng AI và bỏ kết quả chưa lưu.</summary>
    public void Reset()
    {
        _session++;
        _cancel?.Cancel();
        ClearDrafts();
        SelectedGroup = null;
        ErrorText = null;
    }

    /// <summary>Gọi khi bài hoặc trạng thái của chiến dịch thay đổi.</summary>
    public void UpdateScope()
    {
        if (SelectedGroup is null)
        {
            ScopeText = "Chọn nhóm từ khóa cần viết bài.";
        }
        else
        {
            var words = WordsToPlan(out var skipped);
            var vi = KeywordRowViewModel.Vietnamese;
            ScopeText = (words.Count == 0 ? "Không còn từ nào để chia bài" : string.Create(vi, $"Sẽ chia {words.Count:N0} từ, khoảng {Lots(words.Count):N0} lần gọi AI"))
                + (skipped > 0 ? string.Create(vi, $" (bỏ qua {skipped:N0} từ đã có trong các bài).") : ".");
        }

        PlanCommand.NotifyCanExecuteChanged();
        ReplanCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Từ của nhóm chưa thuộc bài nào trong chiến dịch, nhiều lượt tìm trước.</summary>
    private List<ArticleWordViewModel> WordsToPlan(out int skipped)
    {
        var group = SelectedGroup;
        var taken = host.Articles()
            .Where(a => a.Plan is not null)
            .SelectMany(a => a.Plan!.SecondaryKeywords.Append(a.Plan.MainKeyword ?? ""))
            .Select(KeywordInput.Key)
            .ToHashSet(StringComparer.Ordinal);
        var all = _bank.Where(k => group is not null && k.GroupIds.Contains(group.Id)).ToList();
        var words = all.Where(k => !taken.Contains(KeywordInput.Key(k.Text)))
            .OrderByDescending(k => k.Metrics.AvgMonthlySearches ?? -1)
            .Select(k => new ArticleWordViewModel(k.Text, k.Metrics.AvgMonthlySearches))
            .ToList();
        skipped = all.Count - words.Count;
        return words;
    }

    private bool CanPlan() => !IsBusy && host.CanEdit() && SelectedAiModel is not null && SelectedGroup is not null && WordsToPlan(out _).Count > 0;

    [RelayCommand(CanExecute = nameof(CanPlan))]
    private Task PlanAsync() => RunPlanAsync(WordsToPlan(out _));

    private bool CanReplan() => !IsBusy && host.CanEdit() && SelectedAiModel is not null && HasUnassigned;

    /// <summary>Gửi lại các từ chưa xếp được, kể cả từ của lô lỗi.</summary>
    [RelayCommand(CanExecute = nameof(CanReplan))]
    private Task ReplanAsync() => RunPlanAsync([.. _unassigned.Words]);

    private async Task RunPlanAsync(List<ArticleWordViewModel> words)
    {
        if (SelectedAiModel is not { } model || host.CampaignId() is not { } campaignId)
        {
            return;
        }

        var session = _session;
        var added = new List<ArticleDraftViewModel>();
        var assigned = new HashSet<ArticleWordViewModel>();
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        ErrorText = null;
        ProgressText = $"Đang chia bài… lô 1/{Lots(words.Count)}";
        IsBusy = true;
        try
        {
            var used = await campaigns.ListUsedKeywordsAsync(campaignId, cancel.Token);
            _used = used.GroupBy(u => KeywordInput.Key(u.Keyword)).ToDictionary(g => g.Key, g => g.First().CampaignName);

            // Cùng thứ tự với danh sách bài mà AI được biết: bài đã lưu, bài đang xem trước, rồi bài mới của từng lô.
            List<object> known = [.. host.Articles(), .. Drafts.Where(d => d is { IsArticle: true, IsExisting: false })];
            List<string> titles = [.. known.Select(k => k is TopicItemViewModel topic ? topic.Text : ((ArticleDraftViewModel)k).Title)];
            var titleStyle = await host.TitleStyle(cancel.Token);
            await foreach (var lot in planner.PlanAsync([.. words.Select(w => w.Text)], titles, titleStyle, model, cancel.Token))
            {
                if (session != _session)
                {
                    return;
                }

                foreach (var article in lot.Articles)
                {
                    if (article.IsNew)
                    {
                        var draft = new ArticleDraftViewModel(article.Title, article.Intent, article.Reader, UsedIn);
                        added.Add(draft);
                        known.Add(draft);
                    }

                    var target = known[article.Index] as ArticleDraftViewModel ?? DraftOf((TopicItemViewModel)known[article.Index], article, added);
                    List<ArticleWordViewModel> own = [.. article.Keywords.Select(i => words[i])];
                    target.AddWords(own);
                    assigned.UnionWith(own);
                }

                if (lot.Error is not null)
                {
                    // Báo ngay lô lỗi đầu tiên để người dùng hủy sớm khi sai API key hay hết hạn mức.
                    ErrorText ??= $"Lô {lot.Number}/{lot.Total} bị lỗi: {lot.Error}";
                }

                if (lot.Number < lot.Total)
                {
                    ProgressText = $"Đang chia bài… lô {lot.Number + 1}/{lot.Total}";
                }
            }

            if (assigned.Count == 0)
            {
                ErrorText ??= "AI chưa chia được bài nào. Hãy thử lại hoặc chọn AI khác.";
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Giữ các lô đã xong.
        }
        catch (Exception ex) when (session == _session)
        {
            ErrorText = $"Không thực hiện được: {ex.Message}";
        }
        finally
        {
            _cancel = null;
            IsBusy = false;
            ProgressText = string.Empty;
            if (session == _session && assigned.Count > 0)
            {
                Publish(added, words, assigned);
            }
        }
    }

    private string? UsedIn(string keyword) => _used.GetValueOrDefault(KeywordInput.Key(keyword));

    /// <summary>Bản xem trước của một bài đã lưu; tạo khi AI bổ sung từ cho bài đó lần đầu.</summary>
    private ArticleDraftViewModel DraftOf(TopicItemViewModel topic, PlannedArticle suggested, List<ArticleDraftViewModel> added)
    {
        if (Drafts.Concat(added).FirstOrDefault(d => d.TopicId == topic.Id) is { } draft)
        {
            return draft;
        }

        var volumes = _bank.ToDictionary(k => KeywordInput.Key(k.Text), k => k.Metrics.AvgMonthlySearches);
        draft = new ArticleDraftViewModel(topic, suggested, text => new ArticleWordViewModel(text, volumes.GetValueOrDefault(KeywordInput.Key(text))), UsedIn);
        added.Add(draft);
        return draft;
    }

    private void Publish(List<ArticleDraftViewModel> added, List<ArticleWordViewModel> words, HashSet<ArticleWordViewModel> assigned)
    {
        foreach (var draft in added)
        {
            draft.IsChecked = draft.Warning is null;
            draft.PropertyChanged += OnDraftChanged;
        }

        _unassigned.RemoveWords([.. _unassigned.Words.Where(assigned.Contains)]);
        _unassigned.AddWords([.. words.Where(w => !assigned.Contains(w) && !_unassigned.Words.Contains(w))]);
        List<ArticleDraftViewModel> all = [.. Drafts.Where(d => d.IsArticle).Concat(added).OrderByDescending(d => d.Volume)];
        Drafts.Clear();
        foreach (var draft in all)
        {
            Drafts.Add(draft);
        }

        AfterDraftsChanged();
        SelectedDraft = Drafts.FirstOrDefault();
    }

    private bool CanMoveWords() => !IsBusy && SelectedDraft is not null && SelectedMoveTarget is not null;

    [RelayCommand(CanExecute = nameof(CanMoveWords))]
    private void MoveWords()
    {
        var (from, target) = (SelectedDraft!, SelectedMoveTarget!);
        List<ArticleWordViewModel> picked = [.. from.Words.Where(w => w.IsPicked)];
        if (picked.Count == 0)
        {
            ErrorText = "Hãy tick các từ khóa cần chuyển trước.";
            return;
        }

        ErrorText = null;
        Move(from, picked, target);
    }

    // Bài đã lưu không gộp đi được: bài đó vẫn còn trong chiến dịch.
    private bool CanMerge() => !IsBusy && SelectedDraft is { IsArticle: true, IsExisting: false } && SelectedMoveTarget?.Kind == MoveKind.ToArticle;

    [RelayCommand(CanExecute = nameof(CanMerge))]
    private void Merge()
    {
        ErrorText = null;
        Move(SelectedDraft!, [.. SelectedDraft!.Words], SelectedMoveTarget!);
    }

    private void Move(ArticleDraftViewModel from, List<ArticleWordViewModel> words, MoveTarget target)
    {
        var to = target.Kind switch
        {
            MoveKind.ToArticle => target.Draft!,
            MoveKind.ToUnassigned => _unassigned,
            _ => new ArticleDraftViewModel(NewTitle(words), from.Intent, from.Reader, UsedIn),
        };
        from.RemoveWords(words);
        to.AddWords(words);
        if (target.Kind == MoveKind.ToNewArticle)
        {
            to.PropertyChanged += OnDraftChanged;
            Drafts.Insert(Drafts.IndexOf(from) + 1, to);
        }

        if (from is { IsArticle: true, IsExisting: false, Words.Count: 0 })
        {
            from.PropertyChanged -= OnDraftChanged;
            Drafts.Remove(from);
        }

        AfterDraftsChanged();
        SelectedDraft = target.Kind == MoveKind.ToUnassigned && Drafts.Contains(from) ? from : Drafts.Contains(to) ? to : Drafts.FirstOrDefault();
        UpdateMoveTargets();
    }

    private static string NewTitle(List<ArticleWordViewModel> words)
    {
        var text = words.MaxBy(w => w.Volume ?? -1)!.Text;
        return char.ToUpper(text[0], KeywordRowViewModel.Vietnamese) + text[1..];
    }

    private bool CanSave() => !IsBusy && host.CanEdit() && Drafts.Any(d => d is { IsArticle: true, IsChecked: true });

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var session = _session;
        List<ArticleInput> chosen = [.. Drafts.Where(d => d is { IsArticle: true, IsChecked: true }).Select(d => d.ToInput())];
        IsBusy = true;
        ProgressText = "Đang lưu…";
        try
        {
            if (await host.SaveAsync(chosen) && session == _session)
            {
                ClearDrafts();
                ErrorText = null;
            }
        }
        catch (Exception ex) when (session == _session)
        {
            ErrorText = $"Chưa lưu được: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            ProgressText = string.Empty;
            UpdateScope();
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Discard()
    {
        if (dialogs.Confirm("Bỏ kết quả chia bài chưa lưu?"))
        {
            ClearDrafts();
            ErrorText = null;
        }
    }

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    [RelayCommand]
    private void OpenSettings() => SettingsOpener?.Invoke(SettingsViewModel.AiTab);

    private void ClearDrafts()
    {
        foreach (var draft in Drafts)
        {
            draft.PropertyChanged -= OnDraftChanged;
        }

        SelectedDraft = null;
        Drafts.Clear();
        _unassigned.RemoveWords([.. _unassigned.Words]);
        AfterDraftsChanged();
    }

    private void OnDraftChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArticleDraftViewModel.IsChecked))
        {
            UpdateSaveText();
        }
    }

    private void AfterDraftsChanged()
    {
        HasUnassigned = _unassigned.Words.Count > 0;
        Drafts.Remove(_unassigned);
        if (HasUnassigned)
        {
            Drafts.Add(_unassigned);
        }

        HasDrafts = Drafts.Count > 0;
        UpdateSaveText();
        ReplanCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSaveText()
    {
        SaveText = string.Create(KeywordRowViewModel.Vietnamese, $"Lưu {Drafts.Count(d => d is { IsArticle: true, IsChecked: true }):N0} bài");
        SaveCommand.NotifyCanExecuteChanged();
    }

    private void UpdateMoveTargets()
    {
        var current = SelectedDraft;
        MoveTargets = current is null
            ? []
            :
            [
                .. Drafts.Where(d => d.IsArticle && d != current).Select(d => new MoveTarget(MoveKind.ToArticle, d.Title, d)),
                new MoveTarget(MoveKind.ToNewArticle, "(Bài mới)"),
                .. current.IsUnassigned ? Array.Empty<MoveTarget>() : [new MoveTarget(MoveKind.ToUnassigned, "(Bỏ ra khỏi bài)")],
            ];
        SelectedMoveTarget = null;
    }

    private static int Lots(int count) => (count + ArticlePlanningService.LotSize - 1) / ArticlePlanningService.LotSize;
}
