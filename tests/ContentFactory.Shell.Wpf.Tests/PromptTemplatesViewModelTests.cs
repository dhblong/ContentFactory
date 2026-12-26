using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.ContentGeneration.Tests;
using ContentFactory.PromptEngine.Application;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class PromptTemplatesViewModelTests
{
    private readonly FakePromptTemplates _templates = new();
    private readonly FakePromptBuilder _builder = new();
    private readonly FakeKeywordService _keywords = new();
    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly MemoryRepository _repository = new();
    private readonly PromptTemplatesViewModel _vm;
    private int _changes;

    public PromptTemplatesViewModelTests()
    {
        var ai = new ScriptedAi();
        _vm = new PromptTemplatesViewModel(_templates, Composer(), _campaigns, new ArticleWritingService(_repository, ai, ai, new JumpingClock()), _dialogs) { PreviewDelay = TimeSpan.Zero };
        _vm.TemplatesChanged += (_, _) => _changes++;
    }

    [Fact]
    public async Task Parts_follow_the_kind_and_the_example_article_is_previewed()
    {
        await OpenAsync();

        Assert.Equal(["Vai trò", "Nhiệm vụ", "Định dạng", "Góc"], _vm.Parts.Select(p => p.Name));
        Assert.Equal(["Các phần của prompt", null, null, "Hướng biến thể"], _vm.Parts.Select(p => p.Header));
        Assert.Equal((false, "Bài ví dụ"), (_vm.IsDirty, _vm.SelectedCampaign!.Name));
        Assert.Contains("Cách chọn đèn ngủ cho phòng nhỏ", _vm.PreviewText);
        Assert.StartsWith("Dùng chung cho cả 3 loại bài.", _vm.PartHint);
        Assert.Null(_vm.PreviewWarning);

        _vm.SelectedKind = _vm.Kinds[2];
        await _vm.Preview;
        Assert.Equal(["Vai trò", "Định dạng"], _vm.Parts.Select(p => p.Name));
        Assert.Equal(ArticlePromptKind.Social, _builder.Settings!.Kind);
    }

    [Fact]
    public async Task Preview_uses_a_real_article_and_the_unsaved_text()
    {
        var campaign = _campaigns.Seed("Đèn", CampaignState.Draft, "Bài một", "Bài hai");
        _campaigns.Seed("Trống");
        await OpenAsync();
        Assert.Equal(["Đèn", "Bài ví dụ"], _vm.PreviewCampaigns.Select(c => c.Name));

        _vm.SelectedArticle = _vm.PreviewArticles[1];
        Select("Nhiệm vụ");
        await _vm.Preview;
        _vm.Text = "Bản nháp {{topic}}";
        await _vm.Preview;

        Assert.Equal((new PromptDraft(_vm.SelectedPart!.Part.Id, "Bản nháp {{topic}}"), "Bài hai"), (_builder.Draft, Assert.Single(_builder.Articles).Title));
        Assert.Equal(campaign.Id.ToString("N"), _builder.Settings!.Seed);
        Assert.Empty(_templates.Saves);

        _vm.RevertCommand.Execute(null);
        await _vm.Preview;
        Assert.Null(_builder.Draft);
    }

    [Fact]
    public async Task Broken_text_is_explained_not_saved_and_keeps_the_last_preview()
    {
        await OpenAsync();
        Select("Nhiệm vụ");
        await _vm.Preview;
        var preview = _vm.PreviewText;

        _vm.Text = "lỗi";
        await _vm.Preview;

        Assert.Equal(("Có lỗi", false, preview), (_vm.ErrorText, _vm.SaveCommand.CanExecute(null), _vm.PreviewText));
        _vm.RevertCommand.Execute(null);
        Assert.Null(_vm.ErrorText);
    }

    [Fact]
    public async Task Saving_updates_the_list_and_tells_the_campaign_page()
    {
        await OpenAsync();
        Select("Nhiệm vụ");
        Assert.False(_vm.SaveCommand.CanExecute(null));
        _vm.Text = "Viết {{topic}}\r\n";
        Assert.False(_vm.IsDirty);
        _vm.Text = "Mới {{topic}}";

        await _vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal((false, "Đã lưu.", 1, "đã sửa"), (_vm.IsDirty, _vm.Notice, _changes, _vm.SelectedPart!.State));
        Assert.Empty(_dialogs.Confirmations);

        await _vm.ResetCommand.ExecuteAsync(null);
        Assert.Contains("về mặc định", Assert.Single(_dialogs.Confirmations));
        Assert.Equal(("Viết {{topic}}", 2, null, false), (_vm.Text, _changes, _vm.SelectedPart!.State, _vm.ResetCommand.CanExecute(null)));
    }

    [Fact]
    public async Task Losing_information_or_touching_written_articles_asks_first()
    {
        var campaign = _campaigns.Seed("Đèn", CampaignState.Draft, "Bài một");
        await WriteAsync(campaign);
        await OpenAsync();
        Select("Nhiệm vụ");
        _vm.Text = "Viết gì đó";
        _dialogs.ConfirmAnswer = false;

        await _vm.SaveCommand.ExecuteAsync(null);

        var question = Assert.Single(_dialogs.Confirmations);
        Assert.Contains("Mẫu không còn: Tiêu đề bài", question);
        Assert.Contains("Tối đa 1 bài đã viết", question);
        Assert.Equal((0, "Viết gì đó", true, 0), (_templates.Saves.Count, _vm.Text, _vm.IsDirty, _changes));

        // Chiến dịch chỉ có một biến thể nên không dùng hướng biến thể.
        _dialogs.ConfirmAnswer = true;
        Select("Góc");
        _dialogs.Confirmations.Clear();
        _vm.Text = "X\nY";
        await _vm.SaveCommand.ExecuteAsync(null);
        Assert.Empty(_dialogs.Confirmations);
        Assert.Single(_templates.Saves);
    }

    [Fact]
    public async Task Failed_save_keeps_what_was_typed()
    {
        await OpenAsync();
        Select("Nhiệm vụ");
        _vm.Text = "Mới {{topic}}";
        _templates.SaveError = new InvalidOperationException("mất kết nối");

        await _vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal((true, "Mới {{topic}}", false, 0), (_vm.IsDirty, _vm.Text, _vm.IsReadOnly, _changes));
        Assert.Contains("mất kết nối", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Leaving_an_unsaved_part_asks_and_staying_keeps_everything()
    {
        await OpenAsync();
        Select("Nhiệm vụ");
        _vm.Text = "Mới {{topic}}";
        _dialogs.ConfirmAnswer = false;

        Select("Vai trò");
        _vm.SelectedKind = _vm.Kinds[1];
        Assert.Equal(("Nhiệm vụ", "Mới {{topic}}", ArticlePromptKind.Seo), (_vm.SelectedPart!.Name, _vm.Text, _vm.SelectedKind.Kind));
        Assert.Equal(2, _dialogs.Confirmations.Count);

        // Sang trang khác rồi quay lại vẫn còn phần đang sửa.
        await _vm.OpenAsync();
        Assert.Equal("Mới {{topic}}", _vm.Text);

        _dialogs.ConfirmAnswer = true;
        Select("Vai trò");
        Assert.Equal(("Vai trò", "Bạn là cây bút", false), (_vm.SelectedPart!.Name, _vm.Text, _vm.IsDirty));
    }

    [Fact]
    public async Task Locked_part_is_read_only_and_variations_show_every_version()
    {
        await OpenAsync();
        Select("Định dạng");
        Assert.Equal((true, "chỉ xem", null), (_vm.IsReadOnly, _vm.SelectedPart!.State, _vm.ErrorText));

        Select("Góc");
        await _vm.Preview;
        Assert.Equal(2, _builder.Settings!.Variants);
        Assert.Contains("Bản 1", _vm.PreviewText);
        Assert.Contains("Bản 2", _vm.PreviewText);
    }

    [Fact]
    public async Task Written_tab_rebuilds_its_prompts_only_after_a_template_was_saved()
    {
        var campaign = _campaigns.Seed("Đèn", CampaignState.Draft, "Bài một");
        var editor = EditorVm.Create(_campaigns, _dialogs, prompts: _builder);
        await editor.LoadAsync(campaign.Id);
        editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await editor.TabLoad;
        var opened = editor.TabLoad;

        editor.RefreshOpenTab();
        Assert.Same(opened, editor.TabLoad);

        editor.NotifyTemplatesChanged();
        editor.RefreshOpenTab();
        Assert.NotSame(opened, editor.TabLoad);
        await editor.TabLoad;
    }

    [Fact]
    public async Task Closing_the_app_asks_about_an_unsaved_template()
    {
        var main = new MainViewModel(
            new CampaignListViewModel(_campaigns, EditorVm.Create(_campaigns, _dialogs), _dialogs, EditorVm.NoWriting()),
            CrawlerVm.Create(new FakeCrawler(), _campaigns, _dialogs), new KeywordsViewModel(_keywords, _dialogs),
            new WritingStylesViewModel(new FakeWritingStyleService(), _dialogs, EditorVm.NoReview()), EditorVm.Facts(), _vm,
            new DatabaseStartup(new ScriptedMigrator(Result.Success()), new FakeSettingsService()), () => throw new InvalidOperationException());
        await OpenAsync();
        Assert.True(await main.PrepareToCloseAsync(_dialogs));
        Assert.Empty(_dialogs.Confirmations);

        Select("Nhiệm vụ");
        _vm.Text = "Mới {{topic}}";
        _dialogs.ConfirmAnswer = false;
        Assert.False(await main.PrepareToCloseAsync(_dialogs));
        Assert.Contains("Mẫu prompt", Assert.Single(_dialogs.Confirmations));
    }

    [Fact]
    public async Task Load_error_is_shown()
    {
        _templates.ListError = new InvalidOperationException("mất kết nối");
        await _vm.OpenAsync();
        Assert.Contains("mất kết nối", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Lsi_of_the_main_keyword_reaches_the_prompt_without_repeats()
    {
        _keywords.Lsi["đèn ngủ"] = ["Đèn  Ngủ", "đèn bàn", "bóng led", .. Enumerable.Range(0, 20).Select(i => $"từ {i}")];
        var plan = new ArticlePlanDto("đèn ngủ", ["Đèn bàn"], CampaignArticleIntent.Learn, null, 1_500, null);

        await Composer().ComposeAsync(Source(CampaignContentType.Seo, 1, plan, null));
        Assert.Equal(["bóng led", .. Enumerable.Range(0, 14).Select(i => $"từ {i}")], _builder.Articles[0].Lsi);
        Assert.Empty(_builder.Articles[1].Lsi);

        await Composer().ComposeAsync(Source(CampaignContentType.Social, 1, plan));
        Assert.Empty(_builder.Articles[0].Lsi);
    }

    [Theory]
    [InlineData(CampaignContentType.Seo, 1_200, 1_500, 900)]
    [InlineData(CampaignContentType.LongForm, 2_000, 1_500, 900)]
    [InlineData(CampaignContentType.Social, 150, 150, 900)]
    public async Task Word_count_has_a_default_and_is_the_one_checked_later(CampaignContentType type, int typed, int planned, int edited)
    {
        var plan = new ArticlePlanDto("đèn", [], CampaignArticleIntent.Learn, null, 1_500, null);

        var composed = await Composer().ComposeAsync(Source(type, 1, null, plan, plan with { WordCount = 900 }));

        Assert.Equal([typed, planned, edited], _builder.Articles.Select(a => a.WordCount!.Value));
        Assert.Equal([typed, planned, edited], composed.Items.Select(p => p.WordCount!.Value));
    }

    [Fact]
    public async Task Too_few_combinations_is_a_warning()
    {
        _builder.Distinct = 2;
        Assert.Contains("chọn 3 biến thể nhưng mẫu prompt chỉ cho ra 2 bản khác nhau", (await Composer().ComposeAsync(Source(CampaignContentType.Seo, 3, null, null))).Warning);
        Assert.DoesNotContain("khác nhau", (await Composer().ComposeAsync(Source(CampaignContentType.Seo, 2, null, null))).Warning);
    }

    private ArticlePromptComposer Composer() => new(_builder, new FakeWritingStyleService(), new FakeBusinessFactService(), _keywords);

    private static PromptSource Source(CampaignContentType type, int variants, params ArticlePlanDto?[] plans) => new(
        Guid.NewGuid(), new CampaignDetailsInput("C", null, type, "vi", null, variants), [.. plans.Select((p, i) => new TopicItemViewModel(Guid.NewGuid(), $"Bài {i}", i + 1, p))]);

    private async Task OpenAsync()
    {
        await _vm.OpenAsync();
        await _vm.Preview;
    }

    private void Select(string name) => _vm.SelectedPart = _vm.Parts.Single(p => p.Name == name);

    private async Task WriteAsync(CampaignDto campaign)
    {
        var editor = EditorVm.Create(_campaigns, _dialogs, writing: Writer());
        await editor.LoadAsync(campaign.Id);
        editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        await editor.TabLoad;
        await editor.Written.TrialCommand.ExecuteAsync(null);
        await editor.Written.Run;
        _dialogs.Confirmations.Clear();
    }

    private ArticleWritingService Writer()
    {
        var ai = new ScriptedAi();
        ai.Models.Add(new("AI", Ai.AiKind.OpenAI, "k", "m", "", true, 1, 2));
        return new ArticleWritingService(_repository, ai, ai, new JumpingClock());
    }
}

/// <summary>Bốn phần: Vai trò và Định dạng dùng chung, Nhiệm vụ và Góc chỉ cho SEO, Bài dài.</summary>
internal sealed class FakePromptTemplates : IPromptTemplateService
{
    private static readonly ArticlePromptKind[] Every = Enum.GetValues<ArticlePromptKind>();
    private static readonly ArticlePromptKind[] Web = [ArticlePromptKind.Seo, ArticlePromptKind.LongForm];

    private readonly List<PromptPart> _parts =
    [
        new(Guid.NewGuid(), "Vai trò", false, false, Every, "Bạn là cây bút", "Bạn là cây bút"),
        new(Guid.NewGuid(), "Nhiệm vụ", false, false, Web, "Viết {{topic}}", "Viết {{topic}}"),
        new(Guid.NewGuid(), "Định dạng", false, true, Every, "Markdown", "Markdown"),
        new(Guid.NewGuid(), "Góc", true, false, Web, "A\nB", "A\nB"),
    ];

    public List<(string Part, string Text)> Saves { get; } = [];

    public Exception? SaveError { get; set; }

    public Exception? ListError { get; set; }

    public Task<IReadOnlyList<PromptPart>> ListAsync(CancellationToken ct) =>
        ListError is null ? Task.FromResult<IReadOnlyList<PromptPart>>([.. _parts]) : Task.FromException<IReadOnlyList<PromptPart>>(ListError);

    public IReadOnlyList<PromptVariable> Variables(PromptPart part) => part.IsVariation || part.IsLocked ? [] : [new("topic", "Tiêu đề bài", "{{topic}}")];

    public string? Check(PromptPart part, string text) => part.IsLocked || text == "lỗi" ? "Có lỗi" : null;

    public IReadOnlyList<string> Losses(PromptPart part, string text) => part.DefaultText.Contains("{{topic}}") && !text.Contains("{{topic}}") ? ["Tiêu đề bài"] : [];

    public Task<Result> SaveAsync(PromptPart part, string text, CancellationToken ct)
    {
        if (SaveError is not null)
        {
            return Task.FromException<Result>(SaveError);
        }

        Saves.Add((part.Name, text));
        _parts[_parts.FindIndex(p => p.Id == part.Id)] = part with { Text = text };
        return Task.FromResult(Result.Success());
    }
}
