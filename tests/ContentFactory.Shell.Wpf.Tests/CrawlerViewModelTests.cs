using System.IO;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Crawler.Application;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class CrawlerViewModelTests
{
    private readonly FakeCrawler _crawler = new();
    private readonly FakeCampaignService _campaigns = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly CrawlerViewModel _vm;

    public CrawlerViewModelTests()
    {
        _vm = CrawlerVm.Create(_crawler, _campaigns, _dialogs);
        _vm.StartUrl = "https://a.com/";
    }

    private Task Start() => _vm.StartCommand.ExecuteAsync(null);

    [Fact]
    public void Defaults_match_the_spec()
    {
        Assert.Equal((500, 5, 2, 500, true), (_vm.MaxPages, _vm.MaxDepth, _vm.Threads, _vm.DelayMs, _vm.RespectRobots));
        Assert.Equal(
            ["Tất cả", "Lỗi 4xx/5xx", "Chuyển hướng", "Thiếu title", "Title trùng", "Thiếu meta description", "Thiếu H1", "Noindex"],
            _vm.Filters.Select(f => f.Title));
        Assert.Same(_vm.Filters[0], _vm.SelectedFilter);
    }

    [Fact]
    public async Task Start_runs_crawl_and_shows_rows_after_flush()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a", "/b"]), FakeCrawler.Page("/a")]);
        _vm.Threads = 4;

        await Start();

        Assert.Equal(new CrawlOptions(500, 5, 4, 500, true), _crawler.LastOptions);
        Assert.Equal(["https://a.com/", "https://a.com/a"], _vm.VisibleRows.Select(r => r.Url));
        Assert.Equal(2, _vm.CrawledCount);
        Assert.Equal(3, _vm.FoundCount);
        Assert.Equal("Hoàn tất", _vm.StatusText);
        Assert.False(_vm.IsRunning);
        Assert.Equal(1, _vm.VisibleRows[1].Inlinks);
    }

    [Theory]
    [InlineData("a.com", "https://a.com/")]
    [InlineData("  http://a.com/x  ", "http://a.com/x")]
    public async Task Url_without_scheme_gets_https(string typed, string expected)
    {
        _vm.StartUrl = typed;

        await Start();

        Assert.Equal(expected, _crawler.LastStart?.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ftp://a.com")]
    [InlineData("http://")]
    public async Task Invalid_url_shows_error_and_does_not_start(string typed)
    {
        _vm.StartUrl = typed;

        await Start();

        Assert.Equal("URL không hợp lệ. Hãy nhập địa chỉ website, ví dụ https://example.com", Assert.Single(_dialogs.Errors));
        Assert.Equal(0, _crawler.Runs);
    }

    [Fact]
    public async Task Invalid_limits_show_error_and_do_not_start()
    {
        _vm.Threads = 21;

        await Start();

        Assert.Equal("Số luồng phải từ 1 đến 20.", Assert.Single(_dialogs.Errors));
        Assert.Equal(0, _crawler.Runs);
    }

    [Fact]
    public async Task Restart_with_results_asks_and_keeps_them_when_declined()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();
        _dialogs.ConfirmAnswer = false;

        await Start();

        Assert.Equal("Bắt đầu lần crawl mới sẽ xóa kết quả hiện tại. Tiếp tục?", Assert.Single(_dialogs.Confirmations));
        Assert.Equal(1, _crawler.Runs);
        Assert.Single(_vm.VisibleRows);
    }

    [Fact]
    public async Task Restart_clears_old_results()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();

        await Start();

        Assert.Single(_vm.VisibleRows);
        Assert.Equal(1, _vm.CrawledCount);
    }

    [Fact]
    public async Task Settings_are_locked_while_running_and_controls_follow_state()
    {
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();

        Assert.True(_vm.IsRunning);
        Assert.False(_vm.CanEditSettings);
        Assert.False(_vm.StartCommand.CanExecute(null));
        Assert.True(_vm.PauseCommand.CanExecute(null));
        Assert.False(_vm.ResumeCommand.CanExecute(null));

        _vm.PauseCommand.Execute(null);

        Assert.True(_crawler.LastControl!.IsPaused);
        Assert.Equal("Tạm dừng", _vm.StatusText);
        Assert.True(_vm.ResumeCommand.CanExecute(null));

        _vm.ResumeCommand.Execute(null);
        Assert.False(_crawler.LastControl.IsPaused);
        Assert.Equal("Đang chạy", _vm.StatusText);

        _crawler.Gate.SetResult();
        await run;
        Assert.True(_vm.CanEditSettings);
    }

    [Fact]
    public async Task Rows_appear_while_running_when_flushed()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();

        _vm.FlushPending();

        Assert.Single(_vm.VisibleRows);
        _crawler.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Filter_shows_only_pages_with_that_issue_and_counts()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/a", "Đèn"), FakeCrawler.Page("/b", "đèn"), FakeCrawler.Page("/c", h1: false), FakeCrawler.Page("/d", status: 404)]);
        await Start();

        _vm.SelectedFilter = _vm.Filters[4];

        Assert.Equal(["https://a.com/a", "https://a.com/b"], _vm.VisibleRows.Select(r => r.Url));
        Assert.Equal([4, 1, 0, 0, 2, 0, 1, 0], _vm.Filters.Select(f => f.Count));
        Assert.Equal("Title trùng (2)", _vm.Filters[4].Label);
        Assert.False(_vm.HasNoRowsInFilter);

        _vm.SelectedFilter = _vm.Filters[2];
        Assert.Empty(_vm.VisibleRows);
        Assert.True(_vm.HasNoRowsInFilter);
    }

    [Fact]
    public async Task Later_pages_update_duplicate_filter_while_running()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/a", "X"));
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();
        _vm.FlushPending();
        _vm.SelectedFilter = _vm.Filters[4];
        Assert.Empty(_vm.VisibleRows);

        _crawler.Pages.Clear();
        _vm.Enqueue(FakeCrawler.Page("/b", "x"));
        _vm.FlushPending();

        Assert.Equal(2, _vm.VisibleRows.Count);
        _crawler.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Stop_cancels_and_keeps_results()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();

        _vm.StopCommand.Execute(null);
        await run;

        Assert.Equal("Đã dừng", _vm.StatusText);
        Assert.Single(_vm.VisibleRows);
        Assert.False(_vm.IsRunning);
    }

    [Fact]
    public async Task Crawl_failure_is_shown_in_status()
    {
        _crawler.Outcome = Result.Failure(new Error("Crawler.StartBlocked", "URL bắt đầu bị robots.txt chặn."));

        await Start();

        Assert.Equal("Lỗi: URL bắt đầu bị robots.txt chặn.", _vm.StatusText);
    }

    [Fact]
    public async Task Unexpected_crawl_exception_is_shown_in_status()
    {
        var vm = CrawlerVm.Create(new ThrowingCrawler(), _campaigns, _dialogs);
        vm.StartUrl = "a.com";

        await vm.StartCommand.ExecuteAsync(null);

        Assert.Equal("Lỗi: boom", vm.StatusText);
        Assert.False(vm.IsRunning);
    }

    [Fact]
    public async Task Flushing_does_not_reset_detail_lists_that_did_not_change()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a")]);
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();
        _vm.FlushPending();
        var home = _vm.VisibleRows[0];
        _vm.SelectedRow = home;
        var raised = new List<string?>();
        home.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        _vm.Enqueue(FakeCrawler.Page("/z"));
        _vm.FlushPending();
        Assert.Empty(raised);

        _vm.Enqueue(FakeCrawler.Page("/y", links: ["/"]));
        _vm.FlushPending();
        Assert.Equal(["Inlinks", "InlinkSources"], raised);

        _crawler.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Selected_row_outlinks_update_when_a_linked_page_is_crawled()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/", links: ["/a"]));
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();
        _vm.FlushPending();
        _vm.SelectedRow = _vm.VisibleRows[0];

        _vm.Enqueue(FakeCrawler.Page("/a", status: 404));
        _vm.FlushPending();

        Assert.Equal(["https://a.com/a · 404"], _vm.SelectedRow.OutLinkLines);
        _crawler.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Switching_filter_replaces_rows_in_one_change()
    {
        _crawler.Pages.AddRange(Enumerable.Range(0, 50).Select(i => FakeCrawler.Page($"/p{i}", h1: i % 2 == 0)));
        await Start();
        var changes = 0;
        _vm.VisibleRows.CollectionChanged += (_, _) => changes++;

        _vm.SelectedFilter = _vm.Filters[6];
        _vm.SelectedFilter = _vm.Filters[0];

        Assert.Equal(2, changes);
        Assert.Equal(50, _vm.VisibleRows.Count);
    }

    private sealed class ThrowingCrawler : ICrawler
    {
        public Task<Result> RunAsync(
            Uri start, CrawlOptions options, Action<CrawledPage> onPage, CrawlControl control, CancellationToken ct, Action<CrawledPage, string>? onHtml = null) =>
            throw new InvalidOperationException("boom");
    }

    [Fact]
    public async Task Selected_row_details_show_headings_outlinks_and_inlinks()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a", "/x"]), FakeCrawler.Page("/a", status: 404, links: ["/"])]);
        await Start();

        var home = _vm.VisibleRows[0];

        Assert.Equal(["H1 · H /"], home.HeadingLines);
        Assert.Equal(["https://a.com/a · 404", "https://a.com/x · chưa crawl"], home.OutLinkLines);
        Assert.Equal(["https://a.com/a"], home.InlinkSources);
        Assert.Equal(RowStatusKind.Ok, home.StatusKind);
        Assert.Equal(RowStatusKind.Error, _vm.VisibleRows[1].StatusKind);
    }

    [Fact]
    public async Task Export_writes_visible_rows_to_chosen_file()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/a", "Đèn"), FakeCrawler.Page("/b", "đèn"), FakeCrawler.Page("/c")]);
        await Start();
        _vm.SelectedFilter = _vm.Filters[4];
        var path = Path.Combine(Path.GetTempPath(), $"cf-{Guid.NewGuid():N}.csv");
        _dialogs.SaveFileToPick = path;

        try
        {
            await _vm.ExportCsvCommand.ExecuteAsync(null);
            Assert.Equal(3, File.ReadAllLines(path).Length);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.StartsWith("crawl-a.com-", _dialogs.LastSuggestedName);
        Assert.Equal("Đã xuất 2 trang ra tệp CSV.", _vm.Notice);
    }

    [Fact]
    public async Task Export_failure_is_shown()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();
        _dialogs.SaveFileToPick = Path.Combine(Path.GetTempPath(), "khong-co-thu-muc-" + Guid.NewGuid().ToString("N"), "x.csv");

        await _vm.ExportCsvCommand.ExecuteAsync(null);

        Assert.StartsWith("Không lưu được tệp: ", Assert.Single(_dialogs.Errors));
    }

    [Fact]
    public async Task Create_campaign_uses_distinct_titles_of_selected_rows()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/a", "Đèn ngủ"), FakeCrawler.Page("/b", " đèn ngủ "), FakeCrawler.Page("/c", "Đèn bàn"), FakeCrawler.Page("/d", "Khác")]);
        await Start();
        Guid? opened = null;
        _vm.CampaignOpener = id =>
        {
            opened = id;
            return Task.CompletedTask;
        };
        _vm.CanUseDatabase = true;
        _vm.SetSelectedRows([.. _vm.VisibleRows.Take(3)]);

        await _vm.CreateCampaignCommand.ExecuteAsync(null);

        Assert.Equal(["CreateAsync", "AddTopicsAsync"], _campaigns.Calls);
        Assert.Equal("Đèn ngủ\nĐèn bàn", _campaigns.LastTopicsText);
        var created = Assert.Single(await _campaigns.ListAsync(CancellationToken.None));
        Assert.StartsWith("Crawl a.com ", created.Name);
        Assert.Equal(CampaignContentType.Seo, created.ContentType);
        Assert.Equal(created.Id, opened);
    }

    [Fact]
    public async Task Create_campaign_is_disabled_without_database_or_titled_selection()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/d", status: 404));
        await Start();

        _vm.SetSelectedRows([.. _vm.VisibleRows]);
        _vm.CanUseDatabase = false;
        Assert.False(_vm.CreateCampaignCommand.CanExecute(null));

        _vm.CanUseDatabase = true;
        Assert.True(_vm.CreateCampaignCommand.CanExecute(null));

        _vm.SetSelectedRows([]);
        Assert.False(_vm.CreateCampaignCommand.CanExecute(null));
    }

    [Fact]
    public async Task Create_campaign_failure_is_shown()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/a", "Đèn"));
        await Start();
        _vm.CanUseDatabase = true;
        _vm.SetSelectedRows([.. _vm.VisibleRows]);
        _campaigns.NextError = new Error("X", "Lỗi lưu.");

        await _vm.CreateCampaignCommand.ExecuteAsync(null);

        Assert.Equal("Lỗi lưu.", Assert.Single(_dialogs.Errors));
    }
}

public sealed class CrawlerNavigationTests
{
    private readonly FakeCampaignService _service = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeCrawler _crawler = new();

    private MainViewModel Main(out CrawlerViewModel crawler)
    {
        var editor = EditorVm.Create(_service, _dialogs);
        crawler = CrawlerVm.Create(_crawler, _service, _dialogs);
        crawler.StartUrl = "a.com";
        return new MainViewModel(
            new CampaignListViewModel(_service, editor, _dialogs, EditorVm.NoWriting()),
            crawler,
            new KeywordsViewModel(new FakeKeywordService(), _dialogs),
            new WritingStylesViewModel(new FakeWritingStyleService(), new FakeDialogService(), EditorVm.NoReview()), EditorVm.Facts(), EditorVm.Templates(),
            new DatabaseStartup(new ScriptedMigrator(Result.Success()), new FakeSettingsService()),
            () => new SettingsViewModel(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(new FakeAiSettingsService(), new FakeDialogService())));
    }

    [Fact]
    public async Task Leaving_and_returning_keeps_the_same_crawler_and_results()
    {
        var main = Main(out var crawler);
        await main.InitializeAsync();
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _crawler.Gate = new TaskCompletionSource();
        main.ShowCrawlerCommand.Execute(null);
        var run = crawler.StartCommand.ExecuteAsync(null);
        crawler.FlushPending();

        main.ShowSettingsCommand.Execute(0);
        main.ShowCrawlerCommand.Execute(null);

        Assert.Equal(AppPage.Crawler, main.Page);
        Assert.Null(main.Settings);
        Assert.Same(crawler, main.Crawler);
        Assert.True(crawler.IsRunning);
        Assert.Single(crawler.VisibleRows);
        _crawler.Gate.SetResult();
        await run;
    }

    [Fact]
    public async Task Database_readiness_enables_campaign_creation()
    {
        var main = Main(out var crawler);
        Assert.False(crawler.CanUseDatabase);

        await main.InitializeAsync();

        Assert.True(crawler.CanUseDatabase);
    }

    [Fact]
    public async Task Campaign_created_from_crawl_opens_campaigns_page()
    {
        var main = Main(out var crawler);
        await main.InitializeAsync();
        _service.Seed("Cũ");
        _crawler.Pages.Add(FakeCrawler.Page("/a", "Đèn"));
        main.ShowCrawlerCommand.Execute(null);
        await crawler.StartCommand.ExecuteAsync(null);
        crawler.SetSelectedRows([.. crawler.VisibleRows]);
        main.Campaigns.SearchText = "Cũ";

        await crawler.CreateCampaignCommand.ExecuteAsync(null);

        Assert.Equal(AppPage.Campaigns, main.Page);
        Assert.Equal(string.Empty, main.Campaigns.SearchText);
        Assert.StartsWith("Crawl a.com", main.Campaigns.SelectedItem?.Name);
        Assert.Equal(["Đèn"], main.Campaigns.Editor.Topics.Select(t => t.Text));
    }
}
