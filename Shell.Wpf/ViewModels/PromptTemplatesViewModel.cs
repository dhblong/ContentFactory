using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.PromptEngine.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed record PromptKindOption(ArticlePromptKind Kind, string Name);

/// <param name="Header">Tên nhóm hiện phía trên mục đầu tiên của nhóm.</param>
public sealed record PromptPartItem(PromptPart Part, string? Header)
{
    public string Name => Part.Name;

    public string? State => Part.IsLocked ? "chỉ xem" : Part.IsCustom ? "đã sửa" : null;
}

/// <param name="Id">Null là bài ví dụ có sẵn.</param>
public sealed record PreviewCampaign(Guid? Id, string Name);

/// <summary>Trang "Mẫu prompt": sửa câu chữ và hướng biến thể, xem trước bằng bài thật. Không gọi AI.</summary>
public sealed partial class PromptTemplatesViewModel(
    IPromptTemplateService templates, ArticlePromptComposer composer, ICampaignService campaigns, IArticleWritingService writing, IDialogService dialogs) : ObservableObject
{
    private static readonly PreviewCampaign Example = new(null, "Bài ví dụ");

    private IReadOnlyList<PromptPart> _all = [];
    private IReadOnlyList<CampaignSummaryDto> _campaigns = [];
    private PromptKindOption _kind = KindOptions[0];
    private PromptPartItem? _selected;
    private PreviewCampaign? _campaign;
    private PromptSource? _source;
    private int _sourceLoad;
    private int _preview;

    public static IReadOnlyList<PromptKindOption> KindOptions { get; } =
    [
        new(ArticlePromptKind.Seo, "SEO"),
        new(ArticlePromptKind.LongForm, "Bài dài"),
        new(ArticlePromptKind.Social, "Mạng xã hội"),
    ];

    /// <summary>Đã lưu một phần: prompt của các chiến dịch đổi theo.</summary>
    public event EventHandler? TemplatesChanged;

    /// <summary>Chờ người dùng ngừng gõ rồi mới ghép lại bản xem trước.</summary>
    public TimeSpan PreviewDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>Xong khi bản xem trước đã theo kịp lựa chọn và phần đang gõ.</summary>
    public Task Preview { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<PromptKindOption> Kinds => KindOptions;

    /// <summary>Đang sửa dở mà chọn ở lại thì giữ nguyên lựa chọn cũ.</summary>
    public PromptKindOption SelectedKind
    {
        get => _kind;
        set
        {
            if (value is null || value == _kind)
            {
                return;
            }

            if (!LeaveDraft())
            {
                OnPropertyChanged();
                return;
            }

            _kind = value;
            OnPropertyChanged();
            ShowParts(null);
            ShowCampaigns();
        }
    }

    [ObservableProperty]
    public partial IReadOnlyList<PromptPartItem> Parts { get; private set; } = [];

    /// <summary>Đang sửa dở mà chọn ở lại thì giữ nguyên lựa chọn cũ.</summary>
    public PromptPartItem? SelectedPart
    {
        get => _selected;
        set
        {
            // ListBox gán null khi danh sách được nạp lại.
            if (value is null || value.Part.Id == _selected?.Part.Id)
            {
                return;
            }

            if (!LeaveDraft())
            {
                OnPropertyChanged();
                return;
            }

            Open(value);
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevertCommand), nameof(ResetCommand))]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Lý do chưa lưu được phần đang gõ.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? ErrorText { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnly))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(RevertCommand), nameof(ResetCommand))]
    public partial bool IsSaving { get; private set; }

    public bool IsDirty => _selected is { } item && Clean(Text) != item.Part.Text;

    public bool IsReadOnly => IsSaving || _selected is null or { Part.IsLocked: true };

    public string? PartTitle => _selected?.Name;

    /// <summary>Phần đang mở dùng cho loại bài nào và cần lưu ý gì.</summary>
    public string? PartHint => _selected?.Part is not { } part ? null
        : UsedForText(part) + (part.IsLocked ? " Chỉ xem được, vì app dựa vào phần này để tách tiêu đề, mô tả và nội dung bài."
            : part.IsVariation ? " Mỗi dòng một giá trị. Chỉ dùng khi chiến dịch chọn từ 2 biến thể."
            : "");

    public IReadOnlyList<PromptVariable> Variables => _selected is null ? [] : templates.Variables(_selected.Part);

    public bool HasVariables => Variables.Count > 0;

    [ObservableProperty]
    public partial IReadOnlyList<PreviewCampaign> PreviewCampaigns { get; private set; } = [Example];

    public PreviewCampaign? SelectedCampaign
    {
        get => _campaign;
        set
        {
            if (value is not null && value != _campaign)
            {
                _campaign = value;
                OnPropertyChanged();
                Preview = LoadSourceAsync(value);
            }
        }
    }

    [ObservableProperty]
    public partial IReadOnlyList<TopicItemViewModel> PreviewArticles { get; private set; } = [];

    [ObservableProperty]
    public partial TopicItemViewModel? SelectedArticle { get; set; }

    [ObservableProperty]
    public partial string PreviewText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? PreviewWarning { get; private set; }

    /// <summary>Gọi mỗi lần mở trang; phần đang sửa dở được giữ nguyên.</summary>
    public async Task OpenAsync()
    {
        try
        {
            if (!IsDirty)
            {
                _all = await templates.ListAsync(CancellationToken.None);
                ShowParts(_selected?.Part.Id);
            }

            _campaigns = await campaigns.ListAsync(CancellationToken.None);
            ShowCampaigns();
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không tải được mẫu prompt: {ex.Message}");
        }
    }

    partial void OnTextChanged(string value)
    {
        Notice = null;
        ErrorText = IsDirty ? templates.Check(_selected!.Part, value) : null;
        OnPropertyChanged(nameof(IsDirty));
        Preview = RefreshPreviewAsync(PreviewDelay);
    }

    partial void OnSelectedArticleChanged(TopicItemViewModel? value) => Preview = RefreshPreviewAsync(TimeSpan.Zero);

    private bool CanSave() => IsDirty && ErrorText is null && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => StoreAsync(Text, "Đã lưu.");

    private bool CanRevert() => IsDirty && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanRevert))]
    private void Revert() => Text = _selected!.Part.Text;

    private bool CanReset() => _selected is { Part.IsCustom: true } && !IsSaving;

    [RelayCommand(CanExecute = nameof(CanReset))]
    private Task ResetAsync() => StoreAsync(_selected!.Part.DefaultText, "Đã về mặc định.");

    private async Task StoreAsync(string text, string notice)
    {
        var part = _selected!.Part;
        IsSaving = true;
        try
        {
            var isReset = text == part.DefaultText;
            var losses = templates.Losses(part, text);
            var written = await CountWrittenAsync(part);
            List<string> questions = [];
            if (isReset)
            {
                questions.Add($"Đưa phần \"{part.Name}\" về mặc định? Bản đã sửa sẽ mất.");
            }

            if (losses.Count > 0)
            {
                questions.Add($"Mẫu không còn: {string.Join(", ", losses)}. AI viết bài sẽ không biết các thông tin này, trừ khi phần khác có nhắc tới.");
            }

            if (written > 0)
            {
                questions.Add($"Tối đa {written} bài đã viết sẽ hiện \"Prompt đã đổi\". Bài cũ giữ nguyên, app không tự viết lại.");
            }

            if (questions.Count > 0 && !dialogs.Confirm(string.Join("\n\n", isReset ? questions : [.. questions, "Vẫn lưu?"])))
            {
                return;
            }

            var saved = await templates.SaveAsync(part, text, CancellationToken.None);
            if (saved.IsFailure)
            {
                dialogs.ShowError(saved.Error.Message);
                return;
            }

            _all = await templates.ListAsync(CancellationToken.None);
            ShowParts(part.Id);
            Notice = notice;
            TemplatesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không lưu được mẫu prompt: {ex.Message}");
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task<int> CountWrittenAsync(PromptPart part)
    {
        var count = 0;
        foreach (var campaign in await campaigns.ListAsync(CancellationToken.None))
        {
            if (part.Kinds.Contains(KindOf(campaign.ContentType)) && (!part.IsVariation || campaign.VariantsPerTopic > 1))
            {
                count += await writing.CountWrittenAsync(campaign.Id, null, CancellationToken.None);
            }
        }

        return count;
    }

    private bool LeaveDraft() => !IsDirty || dialogs.Confirm($"Phần \"{_selected!.Name}\" đang sửa chưa được lưu. Bỏ phần đang sửa?");

    private void ShowParts(Guid? selected)
    {
        var parts = _all.Where(p => p.Kinds.Contains(_kind.Kind)).ToList();
        var firstVariation = parts.FindIndex(p => p.IsVariation);
        Parts = [.. parts.Select((p, i) => new PromptPartItem(p, i == 0 ? "Các phần của prompt" : i == firstVariation ? "Hướng biến thể" : null))];
        Open(Parts.FirstOrDefault(p => p.Part.Id == selected) ?? Parts.FirstOrDefault());
    }

    private void Open(PromptPartItem? item)
    {
        _selected = item;
        Text = item?.Part.Text ?? string.Empty;
        // Hai phần có thể cùng chữ, khi đó Text không báo đổi.
        ErrorText = null;
        Notice = null;
        foreach (var property in new[] { nameof(SelectedPart), nameof(PartTitle), nameof(PartHint), nameof(Variables), nameof(HasVariables), nameof(IsReadOnly), nameof(IsDirty) })
        {
            OnPropertyChanged(property);
        }

        SaveCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
        ResetCommand.NotifyCanExecuteChanged();
        Preview = RefreshPreviewAsync(TimeSpan.Zero);
    }

    private void ShowCampaigns()
    {
        PreviewCampaigns = [.. _campaigns.Where(c => KindOf(c.ContentType) == _kind.Kind && c.TopicCount > 0).Select(c => new PreviewCampaign(c.Id, c.Name)), Example];
        _campaign = PreviewCampaigns.FirstOrDefault(c => c.Id == _campaign?.Id && c != Example) ?? PreviewCampaigns[0];
        OnPropertyChanged(nameof(SelectedCampaign));
        Preview = LoadSourceAsync(_campaign);
    }

    private async Task LoadSourceAsync(PreviewCampaign campaign)
    {
        var load = ++_sourceLoad;
        PromptSource? source = null;
        if (campaign.Id is { } id)
        {
            try
            {
                var found = await campaigns.GetAsync(id, CancellationToken.None);
                if (load == _sourceLoad && found.IsFailure)
                {
                    dialogs.ShowError(found.Error.Message);
                }

                source = found.IsSuccess ? ToSource(found.Value) : null;
            }
            catch (Exception ex)
            {
                dialogs.ShowError($"Không mở được chiến dịch để xem trước: {ex.Message}");
            }
        }

        if (load != _sourceLoad)
        {
            return;
        }

        var article = SelectedArticle?.Id;
        _source = source ?? ExampleSource(_kind.Kind);
        PreviewArticles = _source.Articles;
        SelectedArticle = PreviewArticles.FirstOrDefault(a => a.Id == article) ?? PreviewArticles.FirstOrDefault();
        await RefreshPreviewAsync(TimeSpan.Zero);
    }

    private async Task RefreshPreviewAsync(TimeSpan delay)
    {
        var preview = ++_preview;
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay);
        }

        // Phần đang gõ có lỗi thì giữ bản xem trước gần nhất.
        if (preview != _preview || ErrorText is not null || _selected?.Part is not { } part || _source is not { } source || SelectedArticle is not { } article)
        {
            return;
        }

        var details = part.IsVariation ? source.Details with { VariantsPerTopic = Math.Max(source.Details.VariantsPerTopic, 2) } : source.Details;
        var composed = await composer.ComposeAsync(source with { Details = details, Articles = [article] }, IsDirty ? new PromptDraft(part.Id, Text) : null);
        if (preview != _preview)
        {
            return;
        }

        PreviewText = !part.IsVariation
            ? composed.Items.FirstOrDefault()?.FullText ?? string.Empty
            : string.Join("\n\n", composed.Items.Select(p => $"────── Bản {p.Variant + 1} ──────\n{p.FullText}"));
        PreviewWarning = composed.Error ?? (_campaign == Example ? null : composed.Warning);
    }

    private static string Clean(string text) => text.ReplaceLineEndings("\n").Trim();

    private static ArticlePromptKind KindOf(CampaignContentType type) => Enum.Parse<ArticlePromptKind>(type.ToString());

    private static string UsedForText(PromptPart part) => part.Kinds.Count == KindOptions.Count
        ? "Dùng chung cho cả 3 loại bài."
        : $"{(part.Kinds.Count == 1 ? "Chỉ dùng cho" : "Dùng chung cho")} {string.Join(" và ", KindOptions.Where(k => part.Kinds.Contains(k.Kind)).Select(k => k.Name))}.";

    private static PromptSource ToSource(CampaignDto dto) => new(
        dto.Id,
        new CampaignDetailsInput(dto.Name, dto.Goal, dto.ContentType, dto.Language, dto.Tone, dto.VariantsPerTopic, dto.WritingStyleId, dto.BusinessProfileId),
        [.. dto.Topics.Select(t => new TopicItemViewModel(t.Id, t.Text, t.Position + 1, t.Plan, t.Facts))]);

    private static PromptSource ExampleSource(ArticlePromptKind kind) => new(
        Guid.Empty,
        new CampaignDetailsInput(Example.Name, "Giúp khách chọn đúng sản phẩm", Enum.Parse<CampaignContentType>(kind.ToString()), "vi", null, 1),
        [
            new TopicItemViewModel(
                Guid.Empty, "Cách chọn đèn ngủ cho phòng nhỏ", 1,
                new ArticlePlanDto("đèn ngủ phòng nhỏ", ["đèn ngủ để bàn", "đèn ngủ treo tường"], CampaignArticleIntent.Compare, "người thuê phòng trọ", ArticleDefaults.WordCount(CampaignArticleIntent.Compare), null)),
        ]);
}
