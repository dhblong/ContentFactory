using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Keywords.Application;
using ContentFactory.Markup;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class CampaignEditorViewModel : ObservableObject
{
    public const int ArticlesTab = 1;

    public const int PromptsTab = 2;

    public const int WrittenTab = 3;

    private readonly ICampaignService service;
    private readonly IDialogService dialogs;
    private readonly IArticleWritingService writing;

    public CampaignEditorViewModel(
        ICampaignService service, IDialogService dialogs, IKeywordService keywords, IArticlePlanningService planner, ArticlePromptComposer prompts,
        IArticleWritingService writing, IArticleReviewService reviews, IMarkupConverter markup, IKeepAwake keepAwake)
    {
        this.service = service;
        this.dialogs = dialogs;
        Plan = new ArticlePlanViewModel(planner, keywords, service, dialogs, new ArticlePlanHost(
            () => CampaignId, () => Name, CanEditTopics, () => Topics, SaveArticlesAsync, ct => prompts.TitleStyleAsync(WritingStyleId, ct)));
        this.writing = writing;
        PromptSource? Source() => CampaignId is { } id ? new PromptSource(id, CurrentInput(), [.. Topics]) : null;
        Prompts = new ArticlePromptsViewModel(prompts, dialogs, Source, new PromptFactsViewModel(CanEditTopics, SaveTopicFactsAsync));
        Written = new WrittenArticlesViewModel(writing, reviews, prompts, markup, keepAwake, dialogs, new WritingHost(Source, () => State, SaveUnsavedDetailsAsync, ChangeStateForWritingAsync));
    }

    /// <summary>Khung "Chia thành bài viết".</summary>
    public ArticlePlanViewModel Plan { get; }

    public ArticlePromptsViewModel Prompts { get; }

    /// <summary>Tab "Bài đã viết".</summary>
    public WrittenArticlesViewModel Written { get; }

    /// <summary>Một chiến dịch không mở trên form vừa đổi trạng thái.</summary>
    public event EventHandler? ChangedElsewhere;

    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    /// <summary>Xong khi dữ liệu của tab đang mở đã tải.</summary>
    public Task TabLoad { get; private set; } = Task.CompletedTask;

    partial void OnSelectedTabChanged(int value) => TabLoad = LoadTabAsync();

    private Task LoadTabAsync() => (HasCampaign, SelectedTab) switch
    {
        (true, ArticlesTab) => Plan.LoadAsync(),
        (true, PromptsTab) => Prompts.RefreshAsync(),
        (true, WrittenTab) => Written.LoadAsync(),
        _ => Task.CompletedTask,
    };

    /// <summary>Bài đã lưu đang mở để sửa.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditingArticle), nameof(IsPlanning), nameof(IsArticleListShown))]
    public partial ArticleEditViewModel? EditedArticle { get; private set; }

    public bool IsEditingArticle => EditedArticle is not null;

    private enum ArticlesPanel
    {
        List,
        Add,
        Plan,
    }

    private ArticlesPanel _panel;

    /// <summary>Khung dán bài mới đang mở phía trên danh sách.</summary>
    public bool IsAdding => IsEditable && _panel == ArticlesPanel.Add;

    /// <summary>Khung chia nhóm từ khóa đang mở thay cho danh sách.</summary>
    public bool IsPlanning => IsEditable && _panel == ArticlesPanel.Plan && !IsEditingArticle;

    public bool IsArticleListShown => !IsPlanning && !IsEditingArticle;

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private void ToggleAdd() => Show(_panel == ArticlesPanel.Add ? ArticlesPanel.List : ArticlesPanel.Add);

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private void ShowPlan() => Show(ArticlesPanel.Plan);

    [RelayCommand]
    private void ShowArticleList() => Show(ArticlesPanel.List);

    private void Show(ArticlesPanel panel)
    {
        _panel = panel;
        OnPropertyChanged(nameof(IsAdding));
        OnPropertyChanged(nameof(IsPlanning));
        OnPropertyChanged(nameof(IsArticleListShown));
    }

    private const string OnlyTextFilesMessage = "Chỉ nhận tệp .txt (UTF-8), mỗi dòng một chủ đề.";

    private const string ConflictMessage =
        "Chiến dịch đã được thay đổi ở nơi khác. Đã tải lại dữ liệu mới nhất — hãy kiểm tra rồi thử lại.";

    // Throws on invalid bytes instead of silently storing U+FFFD; a UTF-8 BOM is still detected and skipped.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private bool _applying;
    private bool _templatesChanged;

    public event EventHandler<Guid>? Saved;

    public ObservableCollection<TopicItemViewModel> Topics { get; } = [];

    public IReadOnlyList<KeyValuePair<CampaignContentType, string>> ContentTypeOptions => DisplayNames.ContentTypeOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew), nameof(IsEditable), nameof(IsAdding), nameof(IsPlanning), nameof(IsArticleListShown), nameof(HasCampaign), nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(AddTopicsCommand), nameof(ToggleAddCommand), nameof(ShowPlanCommand), nameof(ImportFileCommand), nameof(ImportFilesCommand), nameof(RemoveTopicCommand), nameof(ClearTopicsCommand), nameof(EditArticleCommand), nameof(SaveArticleCommand), nameof(MarkReadyCommand), nameof(BackToDraftCommand), nameof(CancelCampaignCommand))]
    public partial Guid? CampaignId { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable), nameof(IsAdding), nameof(IsPlanning), nameof(IsArticleListShown))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(AddTopicsCommand), nameof(ToggleAddCommand), nameof(ShowPlanCommand), nameof(ImportFileCommand), nameof(ImportFilesCommand), nameof(RemoveTopicCommand), nameof(ClearTopicsCommand), nameof(EditArticleCommand), nameof(SaveArticleCommand), nameof(MarkReadyCommand), nameof(BackToDraftCommand), nameof(CancelCampaignCommand))]
    public partial CampaignState? State { get; private set; }

    [ObservableProperty]
    public partial int Version { get; private set; }

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>True when form fields differ from what was last loaded or saved.</summary>
    [ObservableProperty]
    public partial bool IsDirty { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Goal { get; set; }

    [ObservableProperty]
    public partial CampaignContentType ContentType { get; set; }

    [ObservableProperty]
    public partial string Language { get; set; } = "vi";

    [ObservableProperty]
    public partial string? Tone { get; set; }

    [ObservableProperty]
    public partial int VariantsPerTopic { get; set; } = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedStyle))]
    public partial Guid? WritingStyleId { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedStyle))]
    public partial IReadOnlyList<WritingStyleOption> StyleOptions { get; private set; } = [WritingStyleOption.None];

    /// <summary>ComboBox gán null khi danh sách được nạp lại; bỏ qua để không mất lựa chọn đã lưu.</summary>
    public WritingStyleOption? SelectedStyle
    {
        get => StyleOptions.FirstOrDefault(o => o.Id == WritingStyleId);
        set
        {
            if (value is not null)
            {
                WritingStyleId = value.Id;
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedProfile))]
    public partial Guid? BusinessProfileId { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedProfile))]
    public partial IReadOnlyList<BusinessProfileOption> ProfileOptions { get; private set; } = [BusinessProfileOption.None];

    /// <summary>ComboBox gán null khi danh sách được nạp lại; bỏ qua để không mất lựa chọn đã lưu.</summary>
    public BusinessProfileOption? SelectedProfile
    {
        get => ProfileOptions.FirstOrDefault(o => o.Id == BusinessProfileId);
        set
        {
            if (value is not null)
            {
                BusinessProfileId = value.Id;
            }
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTopicsCommand))]
    [NotifyPropertyChangedFor(nameof(PendingTopicLines))]
    public partial string TopicsInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? StatusMessage { get; private set; }

    public bool IsNew => CampaignId is null;

    public bool HasCampaign => CampaignId is not null;

    public bool IsEditable => IsNew || State == CampaignState.Draft;

    /// <summary>Heading of the form: the stored campaign's name, or a placeholder before the first save.</summary>
    public string Title => IsNew ? "Chiến dịch mới" : string.IsNullOrWhiteSpace(Name) ? "(Chưa đặt tên)" : Name;

    /// <summary>Non-blank lines in the paste box: what "Thêm chủ đề" would send (duplicates are dropped by the service).</summary>
    public int PendingTopicLines => TopicsInput.Split('\n').Count(line => !string.IsNullOrWhiteSpace(line));

    partial void OnNameChanged(string value) => MarkDirty();

    partial void OnGoalChanged(string? value) => MarkDirty();

    partial void OnContentTypeChanged(CampaignContentType value) => MarkDirty();

    partial void OnLanguageChanged(string value) => MarkDirty();

    partial void OnToneChanged(string? value) => MarkDirty();

    partial void OnVariantsPerTopicChanged(int value) => MarkDirty();

    partial void OnWritingStyleIdChanging(Guid? value)
    {
        // Phải có mục tương ứng trong danh sách trước khi ComboBox đọc lựa chọn mới.
        if (StyleOptions.All(o => o.Id != value))
        {
            StyleOptions = [.. StyleOptions, new WritingStyleOption(value, WritingStyleOption.DeletedName)];
        }
    }

    partial void OnWritingStyleIdChanged(Guid? value) => MarkDirty();

    /// <summary>Danh sách văn phong hiện có; chiến dịch trỏ tới văn phong đã xóa vẫn thấy được điều đó.</summary>
    public void SetWritingStyles(IReadOnlyList<WritingStyleOption> styles)
    {
        List<WritingStyleOption> options = [WritingStyleOption.None, .. styles];
        if (options.All(o => o.Id != WritingStyleId))
        {
            options.Add(new WritingStyleOption(WritingStyleId, WritingStyleOption.DeletedName));
        }

        StyleOptions = options;
    }

    partial void OnBusinessProfileIdChanging(Guid? value)
    {
        if (ProfileOptions.All(o => o.Id != value))
        {
            ProfileOptions = [.. ProfileOptions, new BusinessProfileOption(value, BusinessProfileOption.DeletedName)];
        }
    }

    partial void OnBusinessProfileIdChanged(Guid? value) => MarkDirty();

    /// <summary>Danh sách hồ sơ hiện có; chiến dịch trỏ tới hồ sơ đã xóa vẫn thấy được điều đó.</summary>
    public void SetBusinessProfiles(IReadOnlyList<BusinessProfileOption> profiles)
    {
        List<BusinessProfileOption> options = [BusinessProfileOption.None, .. profiles];
        if (options.All(o => o.Id != BusinessProfileId))
        {
            options.Add(new BusinessProfileOption(BusinessProfileId, BusinessProfileOption.DeletedName));
        }

        ProfileOptions = options;
    }

    public void StartNew()
    {
        Reset();
        IsOpen = true;
    }

    public void Close()
    {
        Reset();
        IsOpen = false;
    }

    public async Task LoadAsync(Guid id)
    {
        var result = await service.GetAsync(id, CancellationToken.None);
        if (result.IsFailure)
        {
            dialogs.ShowError(result.Error.Message);
            return;
        }

        Apply(result.Value);
        StatusMessage = null;
        IsOpen = true;
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task SaveAsync()
    {
        var result = CampaignId is { } id
            ? await service.UpdateDetailsAsync(id, Version, CurrentInput(), CancellationToken.None)
            : await service.CreateAsync(CurrentInput(), CancellationToken.None);
        if (await ApplyAndNotifyAsync(result))
        {
            StatusMessage = "Đã lưu.";
        }
    }

    private bool CanAddTopics() => HasCampaign && IsEditable && !string.IsNullOrWhiteSpace(TopicsInput);

    [RelayCommand(CanExecute = nameof(CanAddTopics))]
    private async Task AddTopicsAsync()
    {
        if (await ImportAsync(TopicsInput))
        {
            TopicsInput = string.Empty;
            Show(ArticlesPanel.List);
        }
    }

    private bool CanEditTopics() => HasCampaign && IsEditable;

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ImportFileAsync()
    {
        if (dialogs.PickTextFile() is { } path)
        {
            await ImportFilesAsync([path]);
        }
    }

    /// <summary>Imports files dropped onto the topics area: every .txt in one batch, other files skipped and reported.</summary>
    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ImportFilesAsync(IReadOnlyList<string>? paths)
    {
        if (paths is not { Count: > 0 })
        {
            return;
        }

        var textFiles = paths.Where(p => string.Equals(Path.GetExtension(p), ".txt", StringComparison.OrdinalIgnoreCase)).ToList();
        if (textFiles.Count == 0)
        {
            dialogs.ShowError(OnlyTextFilesMessage);
            return;
        }

        var texts = new List<string>(textFiles.Count);
        foreach (var path in textFiles)
        {
            if (await ReadUtf8Async(path) is not { } text)
            {
                return;
            }

            texts.Add(text);
        }

        var skipped = paths.Count - textFiles.Count;
        if (await ImportAsync(string.Join('\n', texts)) && skipped > 0)
        {
            StatusMessage += $" Đã bỏ qua {skipped} tệp không phải .txt.";
        }
    }

    /// <summary>The file's text, or null after telling the user why it could not be read.</summary>
    private async Task<string?> ReadUtf8Async(string path)
    {
        try
        {
            return await File.ReadAllTextAsync(path, StrictUtf8);
        }
        catch (DecoderFallbackException)
        {
            dialogs.ShowError("Tệp không phải UTF-8. Hãy lưu lại tệp với mã hóa UTF-8 (ví dụ trong Notepad: Lưu thành → Mã hóa UTF-8) rồi thử lại.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError($"Không đọc được tệp \"{Path.GetFileName(path)}\": {ex.Message}");
        }

        return null;
    }

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private void EditArticle(TopicItemViewModel? topic) => EditedArticle = topic is null ? null : new ArticleEditViewModel(topic);

    [RelayCommand]
    private void CloseArticle() => EditedArticle = null;

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task SaveArticleAsync()
    {
        if (EditedArticle is { } article && await SaveArticlesAsync([article.ToInput()]))
        {
            EditedArticle = null;
        }
    }

    private async Task<bool> SaveTopicFactsAsync(Guid topicId, TopicFactsDto facts) =>
        CampaignId is { } id && await SaveUnsavedDetailsAsync()
        && await ApplyAndNotifyAsync(await service.SetTopicFactsAsync(id, Version, topicId, facts, CancellationToken.None));

    /// <summary>Trang Mẫu prompt vừa lưu; tab "Bài đã viết" cũng phải ghép lại prompt.</summary>
    public void NotifyTemplatesChanged() => _templatesChanged = true;

    /// <summary>Ghép lại prompt của tab đang mở khi trang khác vừa sửa văn phong, hồ sơ hoặc mẫu prompt.</summary>
    public void RefreshOpenTab()
    {
        // Đang sửa dở một bài thì chưa tải lại, để không mất phần đang sửa.
        var reloadWritten = _templatesChanged && SelectedTab == WrittenTab && !Written.HasUnsavedEdit;
        if (reloadWritten)
        {
            _templatesChanged = false;
        }

        if (SelectedTab == PromptsTab || reloadWritten)
        {
            TabLoad = LoadTabAsync();
        }
    }

    private async Task<bool> SaveArticlesAsync(IReadOnlyList<ArticleInput> articles)
    {
        if (CampaignId is not { } id || !await SaveUnsavedDetailsAsync()
            || !await ApplyAndNotifyAsync(await service.SaveArticlesAsync(id, Version, articles, CancellationToken.None)))
        {
            return false;
        }

        Show(ArticlesPanel.List);
        StatusMessage = $"Đã lưu {articles.Count} bài.";
        return true;
    }

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task RemoveTopicAsync(TopicItemViewModel? topic)
    {
        if (topic is null || CampaignId is not { } id)
        {
            return;
        }

        var written = await writing.CountWrittenAsync(id, topic.Id, CancellationToken.None);
        if ((written == 0 || dialogs.Confirm($"\"{topic.Text}\" đã có {written} bài viết. Xóa cả nội dung đã viết?"))
            && await SaveUnsavedDetailsAsync()
            && await ApplyAndNotifyAsync(await service.RemoveTopicAsync(id, Version, topic.Id, CancellationToken.None)))
        {
            await writing.DeleteAsync(id, topic.Id, CancellationToken.None);
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ClearTopicsAsync()
    {
        var id = CampaignId!.Value;
        var topics = Topics.Select(t => t.Id).ToList();
        var written = await writing.CountWrittenAsync(id, null, CancellationToken.None);
        if (dialogs.Confirm(written == 0 ? "Xóa tất cả chủ đề của chiến dịch này?" : $"Xóa tất cả chủ đề của chiến dịch này, cùng {written} bài đã viết?")
            && await SaveUnsavedDetailsAsync()
            && await ApplyAndNotifyAsync(await service.ClearTopicsAsync(id, Version, CancellationToken.None)))
        {
            // Từng bài một để giữ lịch sử chi phí của chiến dịch.
            foreach (var topic in topics)
            {
                await writing.DeleteAsync(id, topic, CancellationToken.None);
            }
        }
    }

    private bool CanMarkReady() => State == CampaignState.Draft;

    [RelayCommand(CanExecute = nameof(CanMarkReady))]
    private Task MarkReadyAsync() => ChangeStateAsync(CampaignAction.MarkReady);

    private bool CanBackToDraft() => State is CampaignState.Ready or CampaignState.Paused or CampaignState.Completed;

    [RelayCommand(CanExecute = nameof(CanBackToDraft))]
    private Task BackToDraftAsync() => ChangeStateAsync(CampaignAction.BackToDraft);

    private bool CanCancelCampaign() => State is CampaignState.Draft or CampaignState.Ready or CampaignState.Running or CampaignState.Paused;

    [RelayCommand(CanExecute = nameof(CanCancelCampaign))]
    private async Task CancelCampaignAsync()
    {
        if (dialogs.Confirm("Hủy chiến dịch này? Không thể hoàn tác."))
        {
            if (CampaignId is { } id && Written.IsWriting(id))
            {
                await Written.StopAndWaitAsync();
            }

            await ChangeStateAsync(CampaignAction.Cancel);
        }
    }

    private async Task ChangeStateAsync(CampaignAction action)
    {
        if (await SaveUnsavedDetailsAsync())
        {
            await ApplyAndNotifyAsync(await service.ChangeStateAsync(CampaignId!.Value, Version, action, CancellationToken.None));
        }
    }

    /// <summary>Đổi trạng thái chiến dịch đang được viết, dù form đang mở chiến dịch khác.</summary>
    private async Task<string?> ChangeStateForWritingAsync(Guid id, CampaignAction action)
    {
        var current = await service.GetAsync(id, CancellationToken.None);
        var result = current.IsFailure ? current : await service.ChangeStateAsync(id, current.Value.Version, action, CancellationToken.None);
        if (result.IsFailure)
        {
            return result.Error.Message;
        }

        if (CampaignId == id)
        {
            Apply(result.Value, reloadTab: false);
            Saved?.Invoke(this, id);
        }
        else
        {
            ChangedElsewhere?.Invoke(this, EventArgs.Empty);
        }

        return null;
    }

    private async Task<bool> ImportAsync(string text)
    {
        if (!await SaveUnsavedDetailsAsync())
        {
            return false;
        }

        var result = await service.AddTopicsAsync(CampaignId!.Value, Version, text, CancellationToken.None);
        if (!await SucceededAsync(result))
        {
            return false;
        }

        var import = result.Value;
        Apply(import.Campaign);
        // Cleared first so an identical message still counts as new and the toast shows again.
        StatusMessage = null;
        StatusMessage = $"Đã thêm {import.Added}, bỏ {import.SkippedDuplicates} trùng, {import.SkippedBlank} dòng trống.";
        Saved?.Invoke(this, import.Campaign.Id);
        return true;
    }

    // Topic and state actions act on the stored campaign; save pending form edits first so they are not lost.
    private async Task<bool> SaveUnsavedDetailsAsync()
    {
        if (!IsDirty || CampaignId is not { } id)
        {
            return true;
        }

        var result = await service.UpdateDetailsAsync(id, Version, CurrentInput(), CancellationToken.None);
        if (!await SucceededAsync(result))
        {
            return false;
        }

        Apply(result.Value);
        return true;
    }

    private async Task<bool> ApplyAndNotifyAsync(Result<CampaignDto> result)
    {
        if (!await SucceededAsync(result))
        {
            return false;
        }

        Apply(result.Value);
        StatusMessage = null;
        Saved?.Invoke(this, result.Value.Id);
        return true;
    }

    private async Task<bool> SucceededAsync(Result result)
    {
        if (result.IsSuccess)
        {
            return true;
        }

        if (result.Error.Code == CampaignErrorCodes.ConcurrencyConflict && CampaignId is { } id)
        {
            dialogs.ShowError(ConflictMessage);
            await LoadAsync(id);
            Saved?.Invoke(this, id);
            return false;
        }

        dialogs.ShowError(result.Error.Message);
        return false;
    }

    private CampaignDetailsInput CurrentInput() => new(Name, Goal, ContentType, Language, Tone, VariantsPerTopic, WritingStyleId, BusinessProfileId);

    private void MarkDirty()
    {
        if (!_applying)
        {
            IsDirty = true;
        }
    }

    private void Apply(CampaignDto dto, bool reloadTab = true)
    {
        var opened = CampaignId != dto.Id;
        if (opened)
        {
            Plan.Reset();
            EditedArticle = null;
            Show(ArticlesPanel.List);
        }

        _applying = true;
        try
        {
            Name = dto.Name;
            Goal = dto.Goal;
            ContentType = dto.ContentType;
            Language = dto.Language;
            Tone = dto.Tone;
            VariantsPerTopic = dto.VariantsPerTopic;
            WritingStyleId = dto.WritingStyleId;
            BusinessProfileId = dto.BusinessProfileId;
        }
        finally
        {
            _applying = false;
        }

        IsDirty = false;
        Version = dto.Version;
        CampaignId = dto.Id;
        State = dto.State;
        Topics.Clear();
        foreach (var topic in dto.Topics)
        {
            Topics.Add(new TopicItemViewModel(topic.Id, topic.Text, topic.Position + 1, topic.Plan, topic.Facts));
        }

        Plan.UpdateScope();
        if (opened)
        {
            Written.Reset();
        }

        Written.NotifyState();
        if (reloadTab && (opened || SelectedTab is PromptsTab or WrittenTab))
        {
            TabLoad = LoadTabAsync();
        }
    }

    private void Reset()
    {
        _applying = true;
        try
        {
            Name = string.Empty;
            Goal = null;
            ContentType = CampaignContentType.Social;
            Language = "vi";
            Tone = null;
            VariantsPerTopic = 1;
            WritingStyleId = null;
            BusinessProfileId = null;
        }
        finally
        {
            _applying = false;
        }

        IsDirty = false;
        CampaignId = null;
        State = null;
        Version = 0;
        TopicsInput = string.Empty;
        StatusMessage = null;
        Topics.Clear();
        EditedArticle = null;
        Show(ArticlesPanel.List);
        SelectedTab = 0;
        Plan.Reset();
        Written.Reset();
    }
}

/// <summary>Một mục trong ô chọn văn phong của chiến dịch.</summary>
public sealed record WritingStyleOption(Guid? Id, string Name)
{
    public const string DeletedName = "(Văn phong đã bị xóa)";

    public static readonly WritingStyleOption None = new(null, "Không chọn");
}
