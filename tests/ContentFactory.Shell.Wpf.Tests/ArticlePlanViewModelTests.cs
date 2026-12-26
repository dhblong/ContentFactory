using System.IO;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class ArticlePlanViewModelTests
{
    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeKeywordService _keywords = new();
    private readonly FakeArticlePlanner _planner = new();
    private readonly FakePromptBuilder _prompts = new();
    private readonly FakeWritingStyleService _styles = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly CampaignEditorViewModel _editor;
    private readonly CampaignListViewModel _list;

    public ArticlePlanViewModelTests()
    {
        _editor = EditorVm.Create(_campaigns, _dialogs, _keywords, _planner, _prompts, _styles);
        _list = new CampaignListViewModel(_campaigns, _editor, _dialogs, EditorVm.NoWriting());
    }

    private ArticlePlanViewModel Plan => _editor.Plan;

    private static PlannedArticle New(int index, string title, params int[] keywords) => new(index, true, title, CampaignArticleIntent.Ideas, "người thuê nhà", keywords);

    private static ArticlePlanLot Lot(params PlannedArticle[] articles) => new(1, 1, articles, null);

    /// <summary>Nhóm "Đèn ngủ" có a(100), b(900), c, d(50); AI nhận theo thứ tự b, a, d, c.</summary>
    private async Task OpenAsync()
    {
        var group = _keywords.AddGroup("Đèn ngủ").Id;
        _keywords.AddGroup("Khác");
        _keywords.Add("a", 100, group);
        _keywords.Add("b", 900, group);
        _keywords.Add("c", null, group);
        _keywords.Add("d", 50, group);
        _keywords.Add("ngoài nhóm", 5);
        Assert.True(await _list.CreateFromGroupAsync("Đèn ngủ"));
    }

    [Fact]
    public async Task Campaign_from_a_group_opens_ready_to_plan()
    {
        await OpenAsync();

        Assert.Equal(("Đèn ngủ", CampaignContentType.Seo, 1), (_editor.Name, _editor.ContentType, _editor.VariantsPerTopic));
        Assert.Equal(CampaignEditorViewModel.ArticlesTab, _editor.SelectedTab);
        Assert.Equal("Đèn ngủ", Plan.SelectedGroup!.Name);
        Assert.Equal("Sẽ chia 4 từ, khoảng 1 lần gọi AI.", Plan.ScopeText);
        Assert.True(Plan.PlanCommand.CanExecute(null));

        _dialogs.ConfirmAnswer = false;
        Assert.False(await _list.CreateFromGroupAsync("đèn ngủ"));
        Assert.Contains("Đã có chiến dịch", _dialogs.Confirmations.Single());
    }

    [Fact]
    public async Task Planning_previews_articles_and_saves_only_ticked_ones()
    {
        await OpenAsync();
        _campaigns.UsedKeywords.Add(new("D", "Đèn decor"));
        _planner.Runs.Enqueue([Lot(New(0, "Mẫu đèn", 0, 1), New(1, "Bài d", 2))]);

        await Plan.PlanCommand.ExecuteAsync(null);

        Assert.Equal(["b", "a", "d", "c"], _planner.Calls[0].Keywords);
        Assert.Equal(["Mẫu đèn", "Bài d", "Chưa xếp được"], Plan.Drafts.Select(d => d.Title));
        Assert.Equal([true, false, false], Plan.Drafts.Select(d => d.IsChecked));
        Assert.Equal("Từ khóa chính đã có trong chiến dịch \"Đèn decor\"", Plan.Drafts[1].Warning);
        Assert.Equal("b", Plan.Drafts[0].MainWord!.Text);
        Assert.Equal("Lưu 1 bài", Plan.SaveText);
        Assert.Empty(_editor.Topics);

        await Plan.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(_editor.Topics);
        Assert.Equal(("Mẫu đèn", "b", "a", 1_200), (saved.Text, saved.Plan!.MainKeyword, saved.Plan.SecondaryKeywords.Single(), saved.Plan.WordCount));
        Assert.Equal("Tìm ý tưởng · 1.200 từ · b + 1 từ phụ · người thuê nhà", saved.SummaryText);
        Assert.False(Plan.HasDrafts);
        Assert.Equal("Sẽ chia 2 từ, khoảng 1 lần gọi AI (bỏ qua 2 từ đã có trong các bài).", Plan.ScopeText);
    }

    [Fact]
    public async Task Words_can_be_moved_and_articles_merged()
    {
        await OpenAsync();
        _planner.Runs.Enqueue([Lot(New(0, "Một", 0, 1), New(1, "Hai", 2, 3))]);
        await Plan.PlanCommand.ExecuteAsync(null);
        var (one, two) = (Plan.Drafts[0], Plan.Drafts[1]);

        Plan.SelectedMoveTarget = Plan.MoveTargets.Single(t => t.Draft == two);
        Plan.MoveWordsCommand.Execute(null);
        Assert.Contains("tick", Plan.ErrorText);

        // Chuyển từ khóa chính đi: mỗi bài tự chọn lại từ có lượt tìm cao nhất.
        one.Words[0].IsPicked = true;
        Plan.MoveWordsCommand.Execute(null);
        Assert.Null(Plan.ErrorText);
        Assert.Equal(("a", "b"), (one.MainWord!.Text, two.MainWord!.Text));
        Assert.Same(two, Plan.SelectedDraft);

        two.MainWord = two.Words.Single(w => w.Text == "d");
        Plan.SelectedMoveTarget = Plan.MoveTargets.Single(t => t.Kind == MoveKind.ToNewArticle);
        two.Words.Single(w => w.Text == "b").IsPicked = true;
        Plan.MoveWordsCommand.Execute(null);
        Assert.Equal(["Một", "Hai", "B"], Plan.Drafts.Select(d => d.Title));
        Assert.Equal("d", two.MainWord!.Text);

        Plan.SelectedDraft = one;
        Plan.SelectedMoveTarget = Plan.MoveTargets.Single(t => t.Draft == two);
        Plan.MergeCommand.Execute(null);
        Assert.Equal(["Hai", "B"], Plan.Drafts.Select(d => d.Title));
        Assert.Equal(("d", 3), (two.MainWord!.Text, two.Words.Count));

        two.Words[0].IsPicked = true;
        Plan.SelectedMoveTarget = Plan.MoveTargets.Single(t => t.Kind == MoveKind.ToUnassigned);
        Plan.MoveWordsCommand.Execute(null);
        Assert.True(Plan.Drafts[^1].IsUnassigned);
        Assert.True(Plan.HasUnassigned);
    }

    [Fact]
    public async Task Later_plans_extend_saved_articles()
    {
        await OpenAsync();
        _planner.Runs.Enqueue([Lot(New(0, "Một", 1))]);
        await Plan.PlanCommand.ExecuteAsync(null);
        await Plan.SaveCommand.ExecuteAsync(null);
        var id = _editor.Topics[0].Id;

        _planner.Runs.Enqueue([Lot(new PlannedArticle(0, false, "Một", CampaignArticleIntent.Buy, "", [0]), New(1, "Hai", 1))]);
        await Plan.PlanCommand.ExecuteAsync(null);
        Assert.Equal(["Một"], _planner.Calls[1].Known);
        var draft = Plan.Drafts.Single(d => d.IsExisting);
        Assert.Equal(("a", CampaignArticleIntent.Ideas), (draft.MainWord!.Text, draft.Intent));
        Plan.SelectedDraft = draft;
        Plan.SelectedMoveTarget = Plan.MoveTargets[0];
        Assert.False(Plan.MergeCommand.CanExecute(null));

        await Plan.SaveCommand.ExecuteAsync(null);
        Assert.Equal((id, "Một", "a", "b"), (_editor.Topics[0].Id, _editor.Topics[0].Text, _editor.Topics[0].Plan!.MainKeyword, _editor.Topics[0].Plan!.SecondaryKeywords.Single()));
        Assert.Equal("Hai", _editor.Topics[1].Text);
    }

    [Fact]
    public async Task Failed_lot_words_can_be_planned_again_with_the_drafts_known()
    {
        await OpenAsync();
        _planner.Runs.Enqueue([new(1, 2, [New(0, "Một", 0)], null), new(2, 2, [], "hết hạn mức")]);
        await Plan.PlanCommand.ExecuteAsync(null);
        Assert.Equal("Lô 2/2 bị lỗi: hết hạn mức", Plan.ErrorText);
        Assert.Equal([Plan.ErrorText!], _dialogs.Errors);
        Assert.Equal(3, Plan.Drafts[^1].Words.Count);

        _planner.Runs.Enqueue([Lot(new PlannedArticle(0, false, "Một", CampaignArticleIntent.Learn, "", [0]), New(1, "Hai", 1, 2))]);
        await Plan.ReplanCommand.ExecuteAsync(null);

        Assert.Equal(["Một"], _planner.Calls[1].Known);
        Assert.Equal(["Một:2", "Hai:2"], Plan.Drafts.Select(d => $"{d.Title}:{d.Words.Count}"));
        Assert.False(Plan.HasUnassigned);
    }

    [Fact]
    public async Task Cancel_keeps_finished_lots()
    {
        await OpenAsync();
        _planner.Gate = new TaskCompletionSource();
        _planner.Runs.Enqueue([new(1, 2, [New(0, "Một", 0)], null), new(2, 2, [], null)]);
        var run = Plan.PlanCommand.ExecuteAsync(null);
        Assert.True(Plan.IsBusy);
        Plan.CancelCommand.Execute(null);
        await run;

        Assert.Equal(["Một", "Chưa xếp được"], Plan.Drafts.Select(d => d.Title));
        Assert.Null(Plan.ErrorText);
    }

    [Fact]
    public async Task Opening_another_campaign_asks_before_dropping_the_plan()
    {
        await OpenAsync();
        var mine = _editor.CampaignId;
        var other = _campaigns.Seed("Khác");
        await _list.LoadCommand.ExecuteAsync(null);
        _planner.Gate = new TaskCompletionSource();
        _planner.Runs.Enqueue([new(1, 2, [New(0, "Một", 0)], null), new(2, 2, [], null)]);
        var run = Plan.PlanCommand.ExecuteAsync(null);

        _dialogs.ConfirmAnswer = false;
        _list.SelectedItem = _list.Items.Single(i => i.Id == other.Id);
        Assert.Equal((mine, mine), (_editor.CampaignId, _list.SelectedItem?.Id));

        _dialogs.ConfirmAnswer = true;
        _list.SelectedItem = _list.Items.Single(i => i.Id == other.Id);
        await run;
        Assert.Equal(other.Id, _editor.CampaignId);
        Assert.False(Plan.HasDrafts);
        Assert.False(Plan.IsBusy);
    }

    [Fact]
    public async Task Failed_save_keeps_the_preview()
    {
        await OpenAsync();
        _planner.Runs.Enqueue([Lot(New(0, "Một", 0))]);
        await Plan.PlanCommand.ExecuteAsync(null);
        _campaigns.NextError = new Error("x", "Đã có bài trùng.");

        await Plan.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["Đã có bài trùng."], _dialogs.Errors);
        Assert.Equal("Một", Plan.Drafts[0].Title);
        Assert.True(Plan.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Planning_is_only_for_drafts()
    {
        await OpenAsync();
        await _editor.MarkReadyCommand.ExecuteAsync(null);

        Assert.False(Plan.PlanCommand.CanExecute(null));
        Assert.False(_editor.EditArticleCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_typed_topic_can_get_a_plan()
    {
        var campaign = _campaigns.Seed("A", CampaignState.Draft, "đèn");
        await _editor.LoadAsync(campaign.Id);
        Assert.Null(_editor.Topics[0].SummaryText);
        _editor.EditArticleCommand.Execute(_editor.Topics[0]);
        var edit = _editor.EditedArticle!;
        Assert.Equal(1_500, edit.WordCount);
        edit.Intent = CampaignArticleIntent.Buy;
        Assert.Equal(800, edit.WordCount);
        edit.WordCount = 900;
        edit.Intent = CampaignArticleIntent.Learn;
        Assert.Equal(900, edit.WordCount);
        edit.MainKeyword = "đèn bàn";
        edit.Notes = "nhắc bảo hành";

        await _editor.SaveArticleCommand.ExecuteAsync(null);

        Assert.Null(_editor.EditedArticle);
        Assert.Equal(("đèn bàn", "nhắc bảo hành"), (_editor.Topics[0].Plan!.MainKeyword, _editor.Topics[0].Plan!.Notes));
    }

    [Fact]
    public async Task Prompts_use_the_form_and_the_style_and_can_be_copied()
    {
        var style = _styles.Seed("Tư vấn", StyleGuide.Empty with { Address = "xưng mình" });
        var campaign = _campaigns.Seed("A", CampaignState.Draft, "đèn", "ghế");
        await _editor.LoadAsync(campaign.Id);
        _editor.VariantsPerTopic = 2;
        _editor.Goal = "bán hàng";

        _editor.SelectedTab = CampaignEditorViewModel.PromptsTab;
        await _editor.TabLoad;
        Assert.Contains("chưa chọn văn phong", _editor.Prompts.Warning);

        _editor.SetWritingStyles([new(style.Id, style.Name)]);
        _editor.SelectedStyle = _editor.StyleOptions[^1];
        await _editor.Prompts.RefreshAsync();

        Assert.Null(_editor.Prompts.Warning);
        Assert.Equal(("bán hàng", 2, "xưng mình"), (_prompts.Settings!.Goal, _prompts.Settings.Variants, _prompts.Settings.StyleRules[0].Value));
        Assert.Equal(["1. đèn · bản 1", "1. đèn · bản 2", "2. ghế · bản 1", "2. ghế · bản 2"], _editor.Prompts.Items.Select(i => i.Label));
        _editor.Prompts.CopyCommand.Execute(null);
        Assert.Equal("Vai trò\n\nViết đèn #0", _dialogs.CopiedText);

        _prompts.NextError = new Error("x", "Chưa có công thức.");
        await _editor.Prompts.RefreshAsync();
        Assert.Equal("Chưa có công thức.", _editor.Prompts.Warning);
        Assert.False(_editor.Prompts.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Export_writes_one_file_per_prompt_and_asks_before_overwriting()
    {
        var folder = Directory.CreateTempSubdirectory("cf-prompts-");
        try
        {
            var campaign = _campaigns.Seed("A", CampaignState.Draft, "đèn: 5/10?", "ghế");
            await _editor.LoadAsync(campaign.Id);
            _editor.SelectedTab = CampaignEditorViewModel.PromptsTab;
            await _editor.TabLoad;
            _dialogs.FolderToPick = folder.FullName;

            await _editor.Prompts.ExportCommand.ExecuteAsync(null);

            Assert.Equal(["001 đèn  5 10.txt", "002 ghế.txt"], folder.GetFiles().Select(f => f.Name).Order());
            var file = Path.Combine(folder.FullName, "002 ghế.txt");
            Assert.Equal("Vai trò\n\nViết ghế #0", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
            Assert.Contains("Đã xuất 2 tệp", _editor.Prompts.Notice);

            await File.WriteAllTextAsync(file, "đã sửa tay", TestContext.Current.CancellationToken);
            _dialogs.ConfirmAnswer = false;
            await _editor.Prompts.ExportCommand.ExecuteAsync(null);
            Assert.Equal("đã sửa tay", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Keywords_page_creates_a_campaign_from_the_chosen_group()
    {
        _keywords.AddGroup("Đèn ngủ");
        var vm = new KeywordsViewModel(_keywords, _dialogs);
        await vm.LoadCommand.ExecuteAsync(null);
        string? created = null;
        vm.CampaignCreator = name =>
        {
            created = name;
            return Task.CompletedTask;
        };

        Assert.False(vm.CreateCampaignCommand.CanExecute(null));
        vm.SelectedGroup = vm.GroupFilters.Single(g => g.Group?.Name == "Đèn ngủ");
        await vm.CreateCampaignCommand.ExecuteAsync(null);
        Assert.Equal("Đèn ngủ", created);
    }
}
