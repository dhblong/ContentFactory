using Microsoft.Extensions.DependencyInjection;
using ContentFactory.Campaigns.Application.Contracts;
using System.Windows;
using System.Windows.Controls;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.Shell.Wpf.Views;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Loads every view with the app's resources, so a missing StaticResource fails here and not at run time.</summary>
public sealed class XamlSmokeTests
{
    [Fact]
    public void Campaign_views_load_with_app_resources() => WpfUiThread.Run(() =>
    {
        var (list, editor) = Campaigns();
        editor.StartNew();

        Render(new CampaignListView { DataContext = list });
        Render(new CampaignEditorView { DataContext = editor });
    });

    [Fact]
    public void Campaign_editor_shows_plan_article_and_prompts() => WpfUiThread.Run(() =>
    {
        var keywords = new FakeKeywordService();
        var group = keywords.AddGroup("Đèn ngủ").Id;
        foreach (var (text, volume) in new (string, long)[] { ("đèn ngủ đẹp", 2_900), ("mẫu đèn ngủ", 1_300), ("cách chọn đèn ngủ", 480), ("đèn ngủ loại nào tốt", 210), ("đèn", 90) })
        {
            keywords.Add(text, volume, group);
        }

        var planner = new FakeArticlePlanner();
        planner.Runs.Enqueue([new(1, 1,
        [
            new(1, true, "20 mẫu đèn ngủ đẹp cho phòng nhỏ", CampaignArticleIntent.Ideas, "người mới thuê nhà, phòng dưới 15 m²", [0, 1]),
            new(2, true, "Cách chọn đèn ngủ", CampaignArticleIntent.Learn, "người mua đèn lần đầu", [2, 3]),
        ], null)]);
        var service = new FakeCampaignService();
        service.UsedKeywords.Add(new("cách chọn đèn ngủ", "Đèn decor"));
        var editor = EditorVm.Create(service, new FakeDialogService(), keywords, planner);
        editor.LoadAsync(service.Seed("Đèn ngủ", CampaignState.Draft, "chủ đề nhập tay").Id).GetAwaiter().GetResult();
        editor.SelectedTab = CampaignEditorViewModel.ArticlesTab;
        editor.TabLoad.GetAwaiter().GetResult();
        var view = new CampaignEditorView { DataContext = editor };
        Render(view);
        Assert.True(IsShown(view, "Danh sách chủ đề"));
        Assert.False(IsShown(view, "Nhóm từ khóa cần viết bài"));
        editor.ShowPlanCommand.Execute(null);
        Render(view);
        Assert.False(IsShown(view, "Danh sách chủ đề"));
        Assert.True(IsShown(view, "Nhóm từ khóa cần viết bài"));
        Assert.False(IsShown(view, "Mở Cài đặt AI"));
        Assert.False(IsShown(view, "Danh sách bài đề xuất"));

        editor.Plan.PlanCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.True(IsShown(view, "Danh sách bài đề xuất"));
        Assert.True(IsShown(view, "Từ khóa chính của bài đề xuất"));
        Assert.Equal("đèn ngủ đẹp", editor.Plan.Drafts[0].MainWord!.Text);
        editor.Plan.SelectedDraft = editor.Plan.Drafts[1];
        Render(view);
        Assert.Equal("cách chọn đèn ngủ", editor.Plan.Drafts[1].MainWord!.Text);
        Assert.Equal("đèn ngủ đẹp", editor.Plan.Drafts[0].MainWord!.Text);
        editor.Plan.SelectedDraft = editor.Plan.Drafts[^1];
        Render(view);
        Assert.False(IsShown(view, "Từ khóa chính của bài đề xuất"));

        editor.Plan.SaveCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.Equal(["chủ đề nhập tay", "20 mẫu đèn ngủ đẹp cho phòng nhỏ"], editor.Topics.Select(t => t.Text));
        Render(view);
        Assert.True(IsShown(view, "Danh sách chủ đề"));
        editor.EditArticleCommand.Execute(editor.Topics[1]);
        Render(view);
        Assert.True(IsShown(view, "Yêu cầu thêm"));
        Assert.False(IsShown(view, "Danh sách chủ đề"));
        editor.SelectedTab = CampaignEditorViewModel.PromptsTab;
        PumpUntil(editor.TabLoad);
        Render(view);
        Assert.True(IsShown(view, "Nội dung prompt"));
    });

    [Fact]
    public void Review_shows_score_decision_and_editor() => WpfUiThread.Run(() =>
    {
        var bench = new ReviewBench();
        PumpUntil(bench.OpenAsync("20 mẫu đèn ngủ đẹp cho phòng nhỏ", "Cách chọn đèn ngủ", "Đèn ngủ giá rẻ"));
        PumpUntil(bench.ScoreAsync(ReviewBench.Wrong, ReviewBench.Good, ReviewBench.Good));
        var view = new CampaignEditorView { DataContext = bench.Editor };
        bench.Written.Selected = bench.Written.Items[0];
        Render(view);
        Assert.True(IsShown(view, "Kết quả chấm văn phong"));
        Assert.True(IsShown(view, "Ghi chú trả lại"));
        Assert.False(IsShown(view, "Sửa nội dung bài viết"));

        bench.Written.EditCommand.Execute(null);
        Render(view);
        Assert.True(IsShown(view, "Sửa nội dung bài viết"));
        Assert.False(IsShown(view, "Nội dung bài viết"));
    });

    /// <summary>Danh sách từng bị các khung cài đặt đẩy mất ở cỡ cửa sổ mặc định.</summary>
    [Theory]
    [InlineData(CampaignEditorViewModel.ArticlesTab, "Danh sách chủ đề", 760, 740, 450)]
    [InlineData(CampaignEditorViewModel.ArticlesTab, "Danh sách chủ đề", 480, 560, 300)]
    [InlineData(CampaignEditorViewModel.WrittenTab, "Danh sách bài đã viết", 760, 740, 350)]
    [InlineData(CampaignEditorViewModel.WrittenTab, "Danh sách bài đã viết", 480, 560, 120)]
    public void Article_lists_get_most_of_the_page(int tab, string name, double width, double height, double least) => WpfUiThread.Run(() =>
    {
        var service = new FakeCampaignService();
        var editor = EditorVm.Create(service, new FakeDialogService());
        PumpUntil(editor.LoadAsync(service.Seed("Đèn ngủ", CampaignState.Draft, [.. Enumerable.Range(1, 40).Select(i => $"Bài {i}")]).Id));
        editor.SelectedTab = tab;
        PumpUntil(editor.TabLoad);
        var view = new CampaignEditorView { DataContext = editor };
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();

        var list = Descendants<System.Windows.Controls.ListBox>(view).Single(l => System.Windows.Automation.AutomationProperties.GetName(l) == name);
        Assert.True(list.ActualHeight >= least, $"{list.ActualHeight}");
    });

    [Fact]
    public void Written_tab_shows_list_and_article() => WpfUiThread.Run(() =>
    {
        var ai = new ContentFactory.ContentGeneration.Tests.ScriptedAi();
        ai.Models.Add(new("Claude", ContentFactory.Ai.AiKind.Claude, "k", "claude-x", "", true, 3, 15));
        ai.Script("Viết 20 mẫu đèn ngủ đẹp cho phòng nhỏ #0", () => new("# 20 mẫu đèn ngủ đẹp\nMeta description: Gợi ý đèn ngủ cho phòng nhỏ.\n\n## Đèn ngủ để bàn\n\nGiá khoảng [CẦN KIỂM TRA: giá bán] tùy mẫu.", ContentFactory.Ai.AiTextStop.Complete, 1_800, 3_200));
        ai.Script("Viết Cách chọn đèn ngủ #0", ContentFactory.ContentGeneration.Tests.ScriptedAi.Error(ContentFactory.Ai.AiFailure.Rejected));
        var writing = new ContentFactory.ContentGeneration.Application.ArticleWritingService(new ContentFactory.ContentGeneration.Tests.MemoryRepository(), ai, ai, new ContentFactory.ContentGeneration.Tests.JumpingClock());
        var service = new FakeCampaignService();
        var editor = EditorVm.Create(service, new FakeDialogService(), writing: writing);
        editor.LoadAsync(service.Seed("Đèn ngủ", CampaignState.Draft, "20 mẫu đèn ngủ đẹp cho phòng nhỏ", "Cách chọn đèn ngủ", "Đèn ngủ giá rẻ").Id).GetAwaiter().GetResult();
        var view = new CampaignEditorView { DataContext = editor };
        editor.SelectedTab = CampaignEditorViewModel.WrittenTab;
        PumpUntil(editor.TabLoad);
        Render(view);
        Assert.True(IsShown(view, "Danh sách bài đã viết"));
        Assert.False(IsShown(view, "Nội dung bài viết"));
        Assert.False(IsShown(view, "Mở Cài đặt AI để viết bài"));

        // Ô chọn AI bỏ lựa chọn khi danh sách được nạp lại; mức trần đã gõ không được mất theo.
        editor.Written.CapText = "5";
        editor.Written.RefreshAiModels();
        Render(view);
        Assert.Equal(("5", "Claude"), (editor.Written.CapText, editor.Written.SelectedAiModel!.Name));

        editor.Written.Items[2].IsTrial = false;
        PumpUntil(editor.Written.TrialCommand.ExecuteAsync(null));
        PumpUntil(editor.Written.Run);
        editor.Written.Selected = editor.Written.Items[0];
        Render(view);
        Assert.True(IsShown(view, "Nội dung bài viết"));
        Assert.Contains("1 chỗ cần kiểm tra", editor.Written.Items[0].WarningText);
        Assert.Equal(5_000, editor.Written.Items[0].Current!.InputTokens + editor.Written.Items[0].Current!.OutputTokens);
    });

    /// <summary>Chạy hàng đợi giao diện tới khi tác vụ có phần chạy nền xong.</summary>
    private static void PumpUntil(Task task)
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

    [Fact]
    public void App_services_can_build_the_campaign_editor()
    {
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var services = new ServiceCollection().AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration).AddLogging();
        using var provider = services.AddContentFactory(configuration, new ContentFactory.Settings.Infrastructure.XmlSettingsFile(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"cf-{Guid.NewGuid():N}.xml"))).BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<CampaignEditorViewModel>().Prompts);
    }

    [Fact]
    public void State_filter_starts_on_all_states() => WpfUiThread.Run(() =>
    {
        var view = new CampaignListView { DataContext = Campaigns().List };
        Render(view);

        Assert.Equal(0, ((ComboBox)view.FindName("StateFilterBox")).SelectedIndex);
    });

    [Fact]
    public void Settings_views_load_with_app_resources() => WpfUiThread.Run(() =>
    {
        var ai = new FakeAiSettingsService();
        ai.Stored.Add(new("Gemini", ContentFactory.Settings.Application.Contracts.AiProviderKind.Gemini, "k", "m", string.Empty, true, true));
        ai.TestResult = Result.Failure<IReadOnlyList<string>>(
            new Error("AiSettings.QuotaExceeded", "Quota exceeded (HTTP 429)."));
        var aiDialogs = new FakeDialogService();
        var settings = new SettingsViewModel(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(ai, aiDialogs));

        Render(new SettingsView { DataContext = settings });
        settings.SelectedTab = SettingsViewModel.AiTab;
        var aiView = new AiSettingsView { DataContext = settings.Ai };
        Render(aiView);
        settings.Ai.AddCommand.Execute(null);
        Render(aiView);
        settings.Ai.TestCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(aiView);
        Assert.Contains("Quota exceeded", Assert.Single(aiDialogs.Errors));
        Assert.IsType<System.Windows.Media.SolidColorBrush>(
            Application.Current.TryFindResource("TextControlSelectionHighlightColor"));
        Render(new DatabaseSettingsView { DataContext = settings.Database });
    });

    [Fact]
    public void Confirm_dialog_loads_with_app_resources() => WpfUiThread.Run(() =>
    {
        var dialog = new ConfirmDialog("Xóa mục này?");

        Assert.Equal("Xóa mục này?", dialog.Message);
    });

    [Fact]
    public void Google_settings_view_loads_with_app_resources() => WpfUiThread.Run(() =>
    {
        var google = new GoogleServicesSettingsViewModel(new FakeGoogleAuthorization(), new FakeAdsAccounts(), new FakeDialogService());

        Render(new GoogleServicesSettingsView { DataContext = google });
    });

    [Fact]
    public void Keywords_view_loads_with_app_resources() => WpfUiThread.Run(() =>
    {
        var service = new FakeKeywordService();
        var group = service.AddGroup("đèn");
        var keyword = service.Add("đèn ngủ gỗ", 2_900, group.Id);
        service.Add("đèn mới", null);
        service.AddLsi(keyword.Id, "gỗ óc chó");
        service.AiModels.Add(new("Gemini", AiKind.Gemini, "k", "gemini-3-flash", "", true));
        service.Generated = [new("ánh sáng vàng", 880, false)];
        var keywordDialogs = new FakeDialogService();
        var vm = new KeywordsViewModel(service, keywordDialogs);
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new KeywordsView { DataContext = vm };
        Render(view);

        vm.Selected = vm.Rows[0];
        Render(view);
        Assert.Equal(Visibility.Visible, ((Border)view.FindName("SelectionActionBar")).Visibility);

        vm.Selected = vm.Rows[0];
        vm.Detail.GetAwaiter().GetResult();
        vm.GenerateLsiCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        service.GenerateError = new KeywordSourceException("Gemini quota exceeded (HTTP 429).");
        vm.GenerateLsiCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.Equal("Gemini quota exceeded (HTTP 429).", Assert.Single(keywordDialogs.Errors));
        vm.ToggleGroupManagerCommand.Execute(null);
        Render(view);

        Render(new KeywordsView { DataContext = new KeywordsViewModel(new FakeKeywordService(), new FakeDialogService()) });

        // The slide-over panel needs an opaque theme brush; a missing DynamicResource would leave it see-through.
        Assert.IsType<System.Windows.Media.SolidColorBrush>(Application.Current.TryFindResource("SolidBackgroundFillColorBaseBrush"));
    });

    [Fact]
    public void Keywords_page_shows_the_filter_button_and_its_results() => WpfUiThread.Run(() =>
    {
        var service = new FakeKeywordService();
        service.Add("đèn ngủ", 2_900);
        service.Add("@@đèn", 500);
        service.Add("asdkjh", 100);
        service.AiModels.Add(new("Gemini", AiKind.Gemini, "k", "flash", "", true));
        service.FilterLots.Add(new AiFilterLot(1, 1, 0, [KeywordVerdict.Keep, KeywordVerdict.Junk], null));
        var vm = new KeywordsViewModel(service, new FakeDialogService());
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new KeywordsView { DataContext = vm };
        Render(view);
        Assert.True(IsShown(view, "Lọc từ khóa"));
        Assert.False(IsShown(view, "Chủ đề để AI loại từ lạc đề"));

        vm.ToggleFilterCommand.Execute(null);
        vm.FilterKeywordsCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);

        Assert.True(IsShown(view, "Chủ đề để AI loại từ lạc đề"));
        var grid = (DataGrid)view.FindName("KeywordsGrid");
        Assert.Equal(Visibility.Visible, grid.Columns.Single(c => Equals(c.Header, "Kết quả lọc")).Visibility);
        Assert.Equal(2, grid.Items.Count);
    });

    [Fact]
    public void Keywords_page_shows_each_ai_grouping_step() => WpfUiThread.Run(() =>
    {
        var service = new FakeKeywordService();
        service.AddGroup("Bàn ghế");
        service.Add("đèn ngủ gỗ", 2_900);
        service.Add("đèn thả bếp", 500);
        service.AiModels.Add(new("Gemini", AiKind.Gemini, "k", "flash", "", true));
        service.ProposalLots.Add(new GroupProposalLot(1, 1, ["Đèn ngủ", "Đèn thả"], null));
        service.AssignLots.Add(new GroupAssignLot(1, 1, 0, [1, 2], null));
        var vm = new KeywordsViewModel(service, new FakeDialogService());
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new KeywordsView { DataContext = vm };
        Render(view);
        Assert.True(IsShown(view, "Gom nhóm bằng AI"));

        vm.ToggleGroupingCommand.Execute(null);
        Render(view);
        Assert.False(IsShown(view, "Tên nhóm muốn thêm"));
        vm.Grouping.ProposeCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.True(IsShown(view, "Tên nhóm muốn thêm"));
        Assert.True(IsShown(view, "Tên nhóm đề xuất"));
        vm.Grouping.AssignCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.False(IsShown(view, "Tên nhóm muốn thêm"));
        Assert.True(IsShown(view, "Đèn ngủ"));
    });

    [Fact]
    public void Keyword_import_panel_loads_on_every_tab() => WpfUiThread.Run(() =>
    {
        var service = new FakeKeywordService();
        service.Sites.Add("sc-domain:a.vn");
        service.ManualPreview = _ => new ImportPreview(
            [new KeywordCandidate("đèn ngủ", KeywordMetrics.Empty with { AvgMonthlySearches = 2_900 }, CandidateStatus.New, null, null)],
            "Không lấy được lượng tìm kiếm.", "p2");
        service.SearchConsolePreview = (_, _, _) => new ImportPreview(
            [new KeywordCandidate("đèn bàn", KeywordMetrics.Empty, CandidateStatus.Existing, null, new SearchStats(10, 1, 4.5))], null, null);
        var import = new KeywordImportViewModel(service, new FakeDialogService());
        import.OpenAsync().GetAwaiter().GetResult();
        import.ManualText = "đèn ngủ";
        import.PreviewCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(new KeywordImportPanel { DataContext = import });

        import.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        import.SeedKind = KeywordSeedKind.Url;
        Render(new KeywordImportPanel { DataContext = import });

        import.SelectedTab = KeywordImportViewModel.SearchConsoleTab;
        import.PreviewCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(new KeywordImportPanel { DataContext = import });
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Keyword_import_panel_loads_with_ai_filter_results(int models) => WpfUiThread.Run(() =>
    {
        var service = new FakeKeywordService();
        service.AiModels.AddRange(Enumerable.Range(1, models).Select(i => new AiModelChoice($"AI {i}", AiKind.Gemini, "k", "flash", "", i == 1)));
        KeywordCandidate Row(string text, CandidateStatus status = CandidateStatus.New) =>
            new(text, KeywordMetrics.Empty with { AvgMonthlySearches = 2_900 }, status, null, null);
        service.ManualPreview = _ => new ImportPreview(
            [Row("đèn ngủ"), Row("asdkjh"), Row("đèn xe máy"), Row("đèn thả"), Row("@@đèn", CandidateStatus.Strange)], null, null);
        service.FilterLots.Add(new AiFilterLot(
            1, 1, 0, [KeywordVerdict.Keep, KeywordVerdict.Junk, KeywordVerdict.OffTopic, KeywordVerdict.Unchecked], null));
        var import = new KeywordImportViewModel(service, new FakeDialogService());
        import.OpenAsync().GetAwaiter().GetResult();
        import.ManualText = "đèn ngủ";
        import.PreviewCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        import.AiFilterCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        var panel = new KeywordImportPanel { DataContext = import };
        Render(panel);

        // 0 AI: chỉ hiện lối vào Cài đặt; 1 AI: không cần ô chọn; từ 2 AI: có ô chọn.
        Assert.Equal(models > 0, IsShown(panel, "Lọc bằng AI"));
        Assert.Equal(models > 0, IsShown(panel, "Chủ đề để AI loại từ lạc đề"));
        Assert.Equal(models > 1, IsShown(panel, "Chọn AI để lọc từ khóa"));
        Assert.Equal(models == 0, IsShown(panel, "Mở Cài đặt AI"));
    });

    [Fact]
    public void Writing_styles_page_shows_samples_editor_and_rules() => WpfUiThread.Run(() =>
    {
        var service = new FakeWritingStyleService();
        service.Seed("F20 – tư vấn thân thiện", StyleGuide.Empty with { Address = "xưng em, gọi anh/chị" }, "Cách chọn đèn ngủ", "5 mẫu đèn thả bếp");
        service.Seed("Bài bán hàng");
        service.AiModels.Add(new("Gemini", AiKind.Gemini, "k", "flash", "", true));
        service.Analysis = StyleGuide.Empty with { Address = "xưng mình, gọi bạn", Tone = "ấm áp, gần gũi" };
        var vm = new WritingStylesViewModel(service, new FakeDialogService(), EditorVm.NoReview());
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new WritingStylesView { DataContext = vm };

        Render(view);
        Assert.True(IsShown(view, "Phân tích văn phong"));
        Assert.True(IsShown(view, "Cách chọn đèn ngủ"));
        Assert.False(IsShown(view, "Nội dung bài mẫu"));
        Assert.False(IsShown(view, "Chọn AI để phân tích văn phong"));
        Assert.False(IsShown(view, "Mở Cài đặt AI"));

        vm.Selected!.NewSampleCommand.Execute(null);
        Render(view);
        Assert.True(IsShown(view, "Nội dung bài mẫu"));
        vm.Selected.CancelSampleCommand.Execute(null);

        vm.Selected.AnalyzeCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.True(IsShown(view, "Xưng hô"));
        Assert.True(IsShown(view, "Mô tả giọng văn"));
    });

    [Fact]
    public void Sample_row_buttons_keep_their_size_when_a_score_appears() => WpfUiThread.Run(() =>
    {
        var service = new FakeWritingStyleService();
        service.Seed("Tư vấn", null, "Cách chọn đèn ngủ");
        var vm = new WritingStylesViewModel(service, new FakeDialogService(), EditorVm.NoReview());
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new WritingStylesView { DataContext = vm };
        Render(view);
        Size[] Sizes() => [.. Descendants<System.Windows.Controls.Button>(view).Where(b => b.Content is "Xóa" or "Xem / sửa").Select(b => b.RenderSize)];
        var before = Sizes();
        Assert.Equal(2, before.Length);

        vm.Selected!.Samples[0].ScoreText = string.Join(", ", Enumerable.Repeat("62 điểm · Xưng hô sai, Mở bài gần đúng", 12));
        Render(view);

        Assert.Equal(before, Sizes());
    });

    [Fact]
    public void Business_facts_view_shows_facts_form_info_and_drafts() => WpfUiThread.Run(() =>
    {
        var service = new FakeBusinessFactService();
        service.Seed(
            "F20 Decor",
            new(ContentFactory.BusinessFacts.Application.FactKind.Product, "Đèn ngủ gỗ sồi", "Giá 450.000–690.000đ, cao 32 cm, bảo hành 12 tháng", "đèn ngủ, đèn đầu giường", "https://f20.vn/den", new DateOnly(2027, 3, 31)),
            new(ContentFactory.BusinessFacts.Application.FactKind.Policy, "Khuyến mãi tháng 11", "Giảm 10%", "", null, new DateOnly(2026, 11, 30)));
        var vm = new BusinessFactsViewModel(service, new FakeWritingStyleService(), new FakeCampaignService(), new FakeDialogService());
        vm.LoadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new BusinessFactsView { DataContext = vm };
        Render(view);
        Assert.True(IsShown(view, "Đèn ngủ gỗ sồi"));
        Assert.False(IsShown(view, "Tên mục thông tin"));

        vm.Selected!.EditFactCommand.Execute(vm.Selected.Facts[0]);
        Render(view);
        Assert.True(IsShown(view, "Kiểm tra lại trước ngày"));

        vm.Selected.SelectedTab = 1;
        Render(view);
        Assert.True(IsShown(view, "Điều không được viết"));

        vm.Selected.SelectedTab = 2;
        Render(view);
        Assert.True(IsShown(view, "Nội dung tài liệu"));
        vm.Selected.Document = "x";
        service.Lots.Enqueue(new(1, 1, [new(ContentFactory.BusinessFacts.Application.FactKind.Product, "Đèn ngủ gỗ sồi", "Giá 500.000đ", "đèn ngủ", "Đèn ngủ gỗ sồi giá 500k", ["500000"])], 1, null));
        vm.Selected.ExtractCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Render(view);
        Assert.False(IsShown(view, "Nội dung tài liệu"));
        Assert.True(IsShown(view, "Dùng cho"));
    });

    [Fact]
    public void Prompt_tab_shows_the_facts_of_the_selected_article() => WpfUiThread.Run(() =>
    {
        var facts = new FakeBusinessFactService();
        var profile = facts.Seed(
            "F20 Decor",
            new(ContentFactory.BusinessFacts.Application.FactKind.Product, "Đèn ngủ gỗ sồi", "Giá 450.000đ", "đèn ngủ", null, null),
            new(ContentFactory.BusinessFacts.Application.FactKind.Policy, "Khuyến mãi", "Giảm 10%", "", null, new DateOnly(2026, 11, 30)));
        var service = new FakeCampaignService();
        var editor = EditorVm.Create(service, new FakeDialogService(), facts: facts);
        var campaign = service.CreateAsync(new CampaignDetailsInput("Đèn ngủ", null, CampaignContentType.Seo, "vi", null, 1, null, profile.Id), default).GetAwaiter().GetResult().Value;
        service.AddTopicsAsync(campaign.Id, 0, "Cách chọn đèn ngủ\nMẹo dọn nhà", default).GetAwaiter().GetResult();
        editor.SetBusinessProfiles([new(profile.Id, profile.Name)]);
        editor.LoadAsync(campaign.Id).GetAwaiter().GetResult();
        var view = new CampaignEditorView { DataContext = editor };
        Render(view);
        Assert.True(IsShown(view, "Hồ sơ thông tin"));

        editor.SelectedTab = CampaignEditorViewModel.PromptsTab;
        WpfUiThread.Wait(editor.TabLoad);
        Render(view);
        Assert.True(IsShown(view, "Chọn mục để ghim cho bài này"));
        Assert.Contains(Descendants<System.Windows.Controls.Button>(view), b => b.Content is "Bỏ" && b.IsEnabled);
    });

    [Fact]
    public void Prompt_templates_view_edits_inserts_and_keeps_the_selection_when_staying() => WpfUiThread.Run(() =>
    {
        var dialogs = new FakeDialogService();
        var vm = EditorVm.Templates(dialogs);
        WpfUiThread.Wait(vm.OpenAsync());
        var view = new PromptTemplatesView { DataContext = vm };
        Render(view);
        Assert.True(IsShown(view, "Prompt xem trước"));
        var list = Descendants<System.Windows.Controls.ListBox>(view).Single();
        list.SelectedIndex = 1;
        Render(view);
        var editor = Descendants<System.Windows.Controls.TextBox>(view).Single(t => t.Name == "Editor");
        Assert.Equal("Viết {{topic}}", editor.Text);

        editor.CaretIndex = editor.Text.Length;
        var insert = Descendants<System.Windows.Controls.Button>(view).Single(b => b.Content is "Tiêu đề bài");
        insert.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(("Viết {{topic}}{{topic}}", true), (vm.Text, vm.IsDirty));

        dialogs.ConfirmAnswer = false;
        list.SelectedIndex = 0;
        WpfUiThread.Wait(Task.Delay(50));
        Assert.Equal((1, "Nhiệm vụ"), (list.SelectedIndex, vm.SelectedPart!.Name));
        var kinds = Descendants<System.Windows.Controls.ComboBox>(view).First();
        kinds.SelectedIndex = 2;
        WpfUiThread.Wait(Task.Delay(50));
        Assert.Equal((0, 1), (kinds.SelectedIndex, list.SelectedIndex));

        dialogs.ConfirmAnswer = true;
        list.SelectedIndex = 2;
        Render(view);
        Assert.True(editor.IsReadOnly);
    });

    [Fact]
    public void Campaign_setup_dialog_loads() => WpfUiThread.Run(() =>
    {
        var setup = new CampaignSetupViewModel("Đèn ngủ", [new(Guid.NewGuid(), "Tư vấn")], [new(Guid.NewGuid(), "F20"), new(Guid.NewGuid(), "Khác")]);
        var dialog = new CampaignSetupDialog(setup);
        Render((FrameworkElement)dialog.Content);
        Assert.Equal(("Tư vấn", "Không chọn"), (setup.Style.Name, setup.Profile.Name));
        dialog.Close();
    });

    [Fact]
    public void Main_window_loads_on_both_pages() => WpfUiThread.Run(() =>
    {
        var (list, _) = Campaigns();
        var main = new MainViewModel(
            list,
            CrawlerVm.Create(new FakeCrawler(), new FakeCampaignService(), new FakeDialogService()),
            new KeywordsViewModel(new FakeKeywordService(), new FakeDialogService()),
            new WritingStylesViewModel(new FakeWritingStyleService(), new FakeDialogService(), EditorVm.NoReview()), EditorVm.Facts(), EditorVm.Templates(),
            new DatabaseStartup(new ScriptedMigrator(Result.Success()), new FakeSettingsService()),
            () => new SettingsViewModel(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(new FakeAiSettingsService(), new FakeDialogService())));
        var toastService = new WpfToastService();
        var clock = new ManualClock();
        var activity = new ContentFactory.Ai.AiActivity(clock);
        using var indicator = new AiActivityIndicator(activity, clock);
        var window = new MainWindow(main, toastService, null, indicator);
        _ = activity.TrackAsync("Gemini", () => new TaskCompletionSource<int>().Task, CancellationToken.None);
        clock.Advance(35);
        new WpfDialogService(toastService).ShowError("Quota exceeded.");

        Render((FrameworkElement)window.Content);
        var toast = (ErrorToast)window.FindName("GlobalToast");
        Assert.Equal("Quota exceeded.", toast.Message);
        Assert.Equal(Visibility.Visible, toast.Visibility);
        var bar = (FrameworkElement)((AiActivityBar)window.FindName("AiActivity")).Content;
        Assert.Equal(Visibility.Visible, bar.Visibility);
        // Đóng toast không làm hỏng binding: lỗi sau vẫn hiện.
        ((System.Windows.Controls.Button)System.Windows.LogicalTreeHelper.GetChildren((DependencyObject)((System.Windows.Controls.Border)toast.Content).Child).OfType<System.Windows.Controls.Button>().Single())
            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Collapsed, toast.Visibility);
        new WpfDialogService(toastService).ShowError("Quota exceeded.");
        Assert.Equal(Visibility.Visible, toast.Visibility);
        main.ShowSettingsCommand.Execute(SettingsViewModel.AiTab);
        Render((FrameworkElement)window.Content);
        main.ShowCrawlerCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        main.ShowKeywordsCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        main.ShowWritingStylesCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        main.ShowBusinessFactsCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        main.ShowPromptTemplatesCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        window.Close();
    });

    [Fact]
    public void Crawler_view_loads_with_app_resources() => WpfUiThread.Run(() =>
    {
        var crawler = new FakeCrawler();
        crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a", status: 404), FakeCrawler.Page("/b", h1: false)]);
        var vm = CrawlerVm.Create(crawler, new FakeCampaignService(), new FakeDialogService());
        vm.StartUrl = "a.com";
        vm.StartCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new CrawlerView { DataContext = vm };

        Render(view);
        var grid = (System.Windows.Controls.DataGrid)view.FindName("ResultsGrid");
        Assert.Equal(3, grid.Items.Count);

        vm.SelectedRow = vm.VisibleRows[0];
        vm.SelectedFilter = vm.Filters[1];
        Render(view);
        Assert.Single(grid.Items);
    });

    [Fact]
    public void Crawler_view_shows_scores_comparison_and_history() => WpfUiThread.Run(() =>
    {
        var crawls = new FakeCrawlHistory();
        var seo = new FakeSeoHistory();
        var previous = crawls.Seed(DateTimeOffset.UtcNow.AddDays(-1), ContentFactory.Crawler.Application.CrawlRunStatus.Completed,
            [FakeCrawler.Page("/"), FakeCrawler.Page("/old")]);
        seo.Seed(previous.Id, ("/", 40), ("/old", 90));
        var crawler = new FakeCrawler();
        crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a")]);
        var vm = CrawlerVm.Create(crawler, new FakeCampaignService(), new FakeDialogService(), crawls, seo);
        vm.StartUrl = "a.com";
        vm.CanUseDatabase = true;
        vm.StartCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        vm.ShowHistory = true;
        vm.SelectedRow = vm.VisibleRows[0];
        var view = new CrawlerView { DataContext = vm };

        Render(view);

        Assert.True(vm.IsComparing);
        Assert.Equal(2, vm.HistoryItems.Count);
        vm.SelectedFilter = vm.Filters.Single(f => f.Title == "Trang biến mất");
        Render(view);
        Assert.Single(((System.Windows.Controls.DataGrid)view.FindName("ResultsGrid")).Items);
    });

    [Fact]
    public void Empty_crawler_view_loads() => WpfUiThread.Run(() =>
    {
        Render(new CrawlerView { DataContext = CrawlerVm.Create(new FakeCrawler(), new FakeCampaignService(), new FakeDialogService()) });
    });

    private static (CampaignListViewModel List, CampaignEditorViewModel Editor) Campaigns()
    {
        var service = new FakeCampaignService();
        var dialogs = new FakeDialogService();
        var editor = EditorVm.Create(service, dialogs);
        return (new CampaignListViewModel(service, editor, dialogs, EditorVm.NoWriting()), editor);
    }

    /// <summary>Phần tử có tên trợ năng này đang hiện, tức là nó và mọi phần tử cha đều Visible.</summary>
    private static bool IsShown(DependencyObject root, string automationName)
    {
        if (root is UIElement { Visibility: not Visibility.Visible })
        {
            return false;
        }

        return System.Windows.Automation.AutomationProperties.GetName(root) == automationName
            || Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(root))
                .Any(i => IsShown(System.Windows.Media.VisualTreeHelper.GetChild(root, i), automationName));
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) =>
        Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(root))
            .Select(i => System.Windows.Media.VisualTreeHelper.GetChild(root, i))
            .SelectMany(c => c is T match ? Descendants<T>(c).Prepend(match) : Descendants<T>(c));

    private static void Render(FrameworkElement element)
    {
        element.Measure(new Size(1300, 800));
        element.Arrange(new Rect(0, 0, 1300, 800));
        element.UpdateLayout();
    }

}
