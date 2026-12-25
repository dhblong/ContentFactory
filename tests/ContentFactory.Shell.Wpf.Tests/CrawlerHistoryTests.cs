using System.IO;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Crawler.Application;
using ContentFactory.SeoAudit.Application;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class CrawlerHistoryTests
{
    private static readonly DateTimeOffset Earlier = DateTimeOffset.UtcNow.AddDays(-2);
    private readonly FakeCrawler _crawler = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeCrawlHistory _crawls = new();
    private readonly FakeSeoHistory _seo = new();
    private readonly FakeAuditor _auditor = new();
    private readonly FakePageFetcher _fetcher = new();
    private readonly FakeKeywordService _keywords = new();
    private readonly CrawlerViewModel _vm;

    public CrawlerHistoryTests()
    {
        _vm = CrawlerVm.Create(_crawler, new FakeCampaignService(), _dialogs, _crawls, _seo, _auditor, _fetcher, _keywords);
        _vm.StartUrl = "https://a.com/";
        _vm.CanUseDatabase = true;
    }

    private Task Start() => _vm.StartCommand.ExecuteAsync(null);

    private CrawledRowViewModel Row(string path) => _vm.VisibleRows.Single(r => r.Page.Url.AbsolutePath == path);

    private void Show(string title) => _vm.SelectedFilter = _vm.Filters.Single(f => f.Title == title);

    private static string Hash(string path) => CrawlKeys.UrlHash(new Uri("https://a.com" + path));

    [Fact]
    public async Task Pages_get_their_seo_score_while_crawling()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a"), FakeCrawler.Page("/404", status: 404)]);
        _auditor.Scores["/"] = 85;
        _auditor.Scores["/a"] = 40;

        await Start();

        Assert.Equal((85, SeoReportBand.Good), (Row("/").Score, Row("/").ScoreBand));
        Assert.Equal((40, SeoReportBand.Bad), (Row("/a").Score, Row("/a").ScoreBand));
        Assert.Null(Row("/404").Score);
    }

    [Fact]
    public async Task Stored_keywords_are_used_when_scoring()
    {
        _seo.Keywords["a.com"] = new() { [Hash("/")] = "đèn ngủ" };
        _crawler.Pages.AddRange([FakeCrawler.Page("/"), FakeCrawler.Page("/a")]);

        await Start();

        Assert.Equal("đèn ngủ", _auditor.KeywordsUsed["/"]);
        Assert.Null(_auditor.KeywordsUsed["/a"]);
    }

    [Fact]
    public async Task Crawl_scores_with_lsi_from_lookup()
    {
        _seo.Keywords["a.com"] = new() { [Hash("/")] = "Đèn  Ngủ" };
        _keywords.Lsi["đèn ngủ"] = ["gỗ óc chó", "ánh sáng vàng"];
        _crawler.Pages.AddRange([FakeCrawler.Page("/"), FakeCrawler.Page("/a")]);

        await Start();

        Assert.Equal(["gỗ óc chó", "ánh sáng vàng"], _auditor.LsiUsed["/"]);
        Assert.Empty(_auditor.LsiUsed["/a"]!);
    }

    [Fact]
    public async Task Crawl_still_scores_when_the_keyword_bank_fails()
    {
        _seo.Keywords["a.com"] = new() { [Hash("/")] = "đèn ngủ" };
        _keywords.LsiLoadError = new InvalidOperationException("db down");
        _crawler.Pages.Add(FakeCrawler.Page("/"));

        await Start();

        Assert.Empty(_auditor.LsiUsed["/"]!);
        Assert.Equal("Hoàn tất", _vm.StatusText);
    }

    [Fact]
    public async Task Without_a_database_the_keyword_bank_is_not_read()
    {
        _vm.CanUseDatabase = false;
        _crawler.Pages.Add(FakeCrawler.Page("/"));

        await Start();

        Assert.Equal(0, _keywords.LsiLoads);
    }

    [Fact]
    public async Task Finished_crawl_is_saved_with_its_scores()
    {
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a")]);

        await Start();

        var (run, pages) = Assert.Single(_crawls.Runs.Values);
        Assert.Equal(("a.com", new Uri("https://a.com/"), CrawlRunStatus.Completed, 2), (run.Host, run.StartUrl, run.Status, run.Stats.Pages));
        Assert.Equal(new CrawlOptions(), run.Options);
        Assert.True(run.FinishedAt >= run.StartedAt);
        Assert.Equal(2, pages.Count);
        Assert.Equal([Hash("/"), Hash("/a")], _seo.Audits[run.Id].Select(a => a.UrlHash).Order());
        Assert.Equal("Đã lưu vào lịch sử.", _vm.SaveStatus);
    }

    [Fact]
    public async Task Nothing_is_saved_without_a_database()
    {
        _vm.CanUseDatabase = false;
        _crawler.Pages.Add(FakeCrawler.Page("/"));

        await Start();

        Assert.Empty(_crawls.Runs);
        Assert.Equal("Chưa kết nối cơ sở dữ liệu — kết quả sẽ không được lưu.", _vm.SaveStatus);
        Assert.Equal(85 - 15, Row("/").Score);
    }

    [Fact]
    public async Task Stopped_and_failed_runs_keep_their_status()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();
        _vm.StopCommand.Execute(null);
        await run;
        Assert.Equal(CrawlRunStatus.Stopped, Assert.Single(_crawls.Runs.Values).Run.Status);

        _crawls.Runs.Clear();
        _crawler.Gate = null;
        _crawler.Outcome = Result.Failure(new Error("x", "hỏng"));
        await Start();
        var failed = Assert.Single(_crawls.Runs.Values).Run;
        Assert.Equal((CrawlRunStatus.Failed, "hỏng"), (failed.Status, failed.Error));
    }

    [Fact]
    public async Task A_failed_save_keeps_the_results_and_leaves_no_half_saved_run()
    {
        _seo.SaveError = new InvalidOperationException("mất kết nối");
        _crawler.Pages.Add(FakeCrawler.Page("/"));

        await Start();

        Assert.Equal("Không lưu được: mất kết nối", _vm.SaveStatus);
        Assert.Empty(_crawls.Runs);
        Assert.Single(_vm.VisibleRows);
        Assert.False(_vm.IsBusy);
    }

    [Fact]
    public async Task A_new_crawl_is_compared_with_the_previous_completed_run()
    {
        var previous = _crawls.Seed(Earlier, CrawlRunStatus.Completed,
            [FakeCrawler.Page("/", h1: false, links: ["/old"]), FakeCrawler.Page("/same"), FakeCrawler.Page("/old"), FakeCrawler.Page("/down")]);
        _seo.Seed(previous.Id, ("/", 50), ("/same", 70), ("/old", 60), ("/down", 90));
        _crawls.Seed(Earlier.AddDays(1), CrawlRunStatus.Stopped, [FakeCrawler.Page("/")]);
        _crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/new"]), FakeCrawler.Page("/same"), FakeCrawler.Page("/new"), FakeCrawler.Page("/down")]);
        _auditor.Scores["/"] = 80;
        _auditor.Scores["/down"] = 75;

        await Start();

        Assert.True(_vm.IsComparing);
        Assert.Equal(previous.Id, _vm.ComparedRun?.Id);
        Assert.Empty(_vm.ComparisonWarnings);
        Assert.Equal((RowChange.Improved, "▲ 30"), (Row("/").Change, Row("/").ScoreDeltaText));
        Assert.Equal((RowChange.Same, "="), (Row("/same").Change, Row("/same").ScoreDeltaText));
        Assert.Equal((RowChange.New, "Mới"), (Row("/new").Change, Row("/new").ScoreDeltaText));
        Assert.Equal((RowChange.Worse, "▼ 15"), (Row("/down").Change, Row("/down").ScoreDeltaText));
        Assert.Equal(["Trang mới (1)", "Trang biến mất (1)", "Đã cải thiện (1)", "Kém đi (1)"], _vm.Filters.Skip(8).Select(f => f.Label));

        Show("Trang biến mất");
        var gone = Assert.Single(_vm.VisibleRows);
        Assert.Equal(("/old", RowChange.Gone, 60), (gone.Page.Url.AbsolutePath, gone.Change, gone.Score));

        Assert.Contains("Thiếu H1: 1 → 0 (−1)", _vm.ComparisonMetrics.Select(m => m.Text));
        Assert.Contains("Điểm SEO trung bình: 68 → 74 (+6)", _vm.ComparisonMetrics.Select(m => m.Text));
        Assert.Equal(MetricTrend.Better, _vm.ComparisonMetrics.Single(m => m.Name == "Thiếu H1").Trend);
    }

    [Fact]
    public async Task Check_lines_mark_rules_that_changed()
    {
        var previous = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        _seo.Seed(previous.Id, ("/", 50));
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _auditor.Scores["/"] = 90;

        await Start();

        var title = Row("/").CheckLines.Single(l => l.Code == "TITLE_LENGTH");
        Assert.Equal((SeoCheckResult.Pass, "mới đạt"), (title.Result, title.ChangeText));
        Assert.Equal(string.Empty, Row("/").CheckLines.Single(l => l.Code == "SINGLE_H1").ChangeText);
    }

    [Fact]
    public async Task Comparison_warns_about_different_settings_unfinished_runs_and_rule_changes()
    {
        var previous = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")], new CrawlOptions(MaxPages: 100));
        _seo.Audits[previous.Id] = [new PageAudit("https://a.com/", Hash("/"), FakeAuditor.Report(50, rulesVersion: 0))];
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        _crawler.Outcome = Result.Failure(new Error("x", "hỏng"));

        await Start();

        Assert.Equal(3, _vm.ComparisonWarnings.Count);
        Assert.Contains(_vm.ComparisonWarnings, w => w.StartsWith("Thiết lập khác lần trước", StringComparison.Ordinal));
        Assert.Contains(_vm.ComparisonWarnings, w => w.StartsWith("Lần crawl này chưa chạy hết", StringComparison.Ordinal));
        Assert.Contains(_vm.ComparisonWarnings, w => w.StartsWith("Bộ tiêu chí SEO đã thay đổi", StringComparison.Ordinal));
        Assert.Equal(string.Empty, Row("/").ScoreDeltaText);
        Assert.DoesNotContain(_vm.ComparisonMetrics, m => m.Name == "Điểm SEO trung bình");
    }

    [Fact]
    public async Task Without_an_earlier_completed_run_nothing_is_compared()
    {
        _crawls.Seed(Earlier, CrawlRunStatus.Stopped, [FakeCrawler.Page("/")]);
        _crawler.Pages.Add(FakeCrawler.Page("/"));

        await Start();

        Assert.False(_vm.IsComparing);
        Assert.Equal(8, _vm.Filters.Count);
        Assert.Equal(string.Empty, Row("/").ScoreDeltaText);
    }

    [Fact]
    public async Task History_lists_the_typed_website_newest_first_with_seo_averages()
    {
        var older = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/"), FakeCrawler.Page("/a")]);
        var newer = _crawls.Seed(Earlier.AddDays(1), CrawlRunStatus.Stopped, [FakeCrawler.Page("/")]);
        _seo.Seed(older.Id, ("/", 80), ("/a", 60));
        _vm.StartUrl = "www.a.com";

        _vm.ShowHistory = true;
        await _vm.LoadHistoryCommand.ExecuteAsync(null);

        Assert.Equal([newer.Id, older.Id], _vm.HistoryItems.Select(i => i.Run.Id));
        Assert.Equal(("2 trang · Hoàn tất", "Điểm SEO 70"), (_vm.HistoryItems[1].Detail, _vm.HistoryItems[1].ScoreText));
        Assert.Equal(("1 trang · Đã dừng", string.Empty), (_vm.HistoryItems[0].Detail, _vm.HistoryItems[0].ScoreText));
        Assert.Equal("Lịch sử crawl của a.com", _vm.HistoryTitle);
    }

    [Fact]
    public async Task History_needs_a_database()
    {
        _vm.CanUseDatabase = false;

        await _vm.LoadHistoryCommand.ExecuteAsync(null);

        Assert.Empty(_vm.HistoryItems);
        Assert.Equal("Chưa kết nối cơ sở dữ liệu nên chưa có lịch sử.", _vm.HistoryMessage);
    }

    [Fact]
    public async Task Opening_a_saved_run_shows_it_compared_with_its_own_previous_run()
    {
        var first = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        var second = _crawls.Seed(Earlier.AddDays(1), CrawlRunStatus.Completed, [FakeCrawler.Page("/"), FakeCrawler.Page("/b", links: ["/"])]);
        _crawls.Seed(Earlier.AddDays(1.5), CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        _seo.Seed(first.Id, ("/", 40));
        _seo.Seed(second.Id, ("/", 60), ("/b", 90));
        await _vm.LoadHistoryCommand.ExecuteAsync(null);

        await _vm.OpenRunCommand.ExecuteAsync(_vm.HistoryItems.Single(i => i.Run.Id == second.Id));

        Assert.Equal(["/", "/b"], _vm.VisibleRows.Select(r => r.Page.Url.AbsolutePath));
        Assert.Equal((60, "▲ 20"), (Row("/").Score, Row("/").ScoreDeltaText));
        Assert.Equal(1, Row("/").Inlinks);
        Assert.Equal(first.Id, _vm.ComparedRun?.Id);
        Assert.Equal(2, _vm.CrawledCount);
        Assert.False(_vm.IsLatestRun);
        Assert.True(_vm.HistoryItems.Single(i => i.Run.Id == second.Id).IsShown);
    }

    [Fact]
    public async Task Opening_replaces_unsaved_results_only_after_asking()
    {
        var saved = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/saved")]);
        _vm.CanUseDatabase = false;
        _crawler.Pages.Add(FakeCrawler.Page("/live"));
        await Start();
        _vm.CanUseDatabase = true;
        await _vm.LoadHistoryCommand.ExecuteAsync(null);
        _dialogs.ConfirmAnswer = false;

        await _vm.OpenRunCommand.ExecuteAsync(_vm.HistoryItems.Single(i => i.Run.Id == saved.Id));

        Assert.Equal("/live", Assert.Single(_vm.VisibleRows).Page.Url.AbsolutePath);
        Assert.Single(_dialogs.Confirmations);
    }

    [Fact]
    public async Task Opening_and_deleting_are_blocked_while_crawling()
    {
        _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        await _vm.LoadHistoryCommand.ExecuteAsync(null);
        var item = _vm.HistoryItems[0];
        _crawler.Gate = new TaskCompletionSource();
        var run = Start();

        Assert.False(_vm.OpenRunCommand.CanExecute(item));
        Assert.False(_vm.DeleteRunCommand.CanExecute(item));

        _crawler.Gate.SetResult();
        await run;
        Assert.True(_vm.OpenRunCommand.CanExecute(item));
    }

    [Fact]
    public async Task Deleting_a_run_asks_first_and_removes_it_from_both_modules()
    {
        var run = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        _seo.Seed(run.Id, ("/", 50));
        await _vm.LoadHistoryCommand.ExecuteAsync(null);
        _dialogs.ConfirmAnswer = false;

        await _vm.DeleteRunCommand.ExecuteAsync(_vm.HistoryItems[0]);
        Assert.Single(_crawls.Runs);

        _dialogs.ConfirmAnswer = true;
        await _vm.DeleteRunCommand.ExecuteAsync(_vm.HistoryItems[0]);

        Assert.Equal([run.Id], _crawls.Deleted);
        Assert.Equal([run.Id], _seo.Deleted);
        Assert.Empty(_vm.HistoryItems);
        Assert.StartsWith("Xóa lần crawl", _dialogs.Confirmations[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rescoring_saves_the_keyword_fetches_again_and_updates_row_and_store()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();
        var runId = Assert.Single(_crawls.Runs.Keys);
        _vm.SelectedRow = Row("/");
        _vm.SelectedRow.KeywordInput = " đèn ngủ ";
        _keywords.Lsi["đèn ngủ"] = ["gỗ óc chó"];
        _auditor.Scores["/"] = 95;

        await _vm.RescoreCommand.ExecuteAsync(null);

        Assert.Equal([new Uri("https://a.com/")], _fetcher.Fetched);
        Assert.Equal("đèn ngủ", _auditor.KeywordsUsed["/"]);
        Assert.Equal(["gỗ óc chó"], _auditor.LsiUsed["/"]);
        Assert.Equal(95, Row("/").Score);
        Assert.Equal("đèn ngủ", _seo.Keywords["a.com"][Hash("/")]);
        var (source, audit) = Assert.Single(_seo.Replaced);
        Assert.Equal((runId, 95), (source, audit.Report.Score));
        Assert.Equal("Đã chấm lại: 95 điểm.", _vm.Notice);
    }

    [Fact]
    public async Task Rescoring_reports_a_page_that_no_longer_loads()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();
        _vm.SelectedRow = Row("/");
        _fetcher.Result = new FetchResult(null, null, null, null, false, 0, "Hết thời gian chờ (20 giây).");

        await _vm.RescoreCommand.ExecuteAsync(null);

        Assert.Equal("Không tải lại được trang: Hết thời gian chờ (20 giây).", Assert.Single(_dialogs.Errors));
        Assert.Equal(70, Row("/").Score);
    }

    [Fact]
    public async Task Rescoring_is_only_for_the_newest_run()
    {
        var older = _crawls.Seed(Earlier, CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        _crawls.Seed(Earlier.AddDays(1), CrawlRunStatus.Completed, [FakeCrawler.Page("/")]);
        await _vm.LoadHistoryCommand.ExecuteAsync(null);
        await _vm.OpenRunCommand.ExecuteAsync(_vm.HistoryItems.Single(i => i.Run.Id == older.Id));
        _vm.SelectedRow = Row("/");

        Assert.False(_vm.RescoreCommand.CanExecute(null));

        await _vm.OpenRunCommand.ExecuteAsync(_vm.HistoryItems[0]);
        _vm.SelectedRow = Row("/");
        Assert.True(_vm.RescoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task Csv_export_adds_the_seo_score()
    {
        _crawler.Pages.Add(FakeCrawler.Page("/"));
        await Start();
        var path = Path.Combine(Path.GetTempPath(), $"cf-{Guid.NewGuid():N}.csv");
        _dialogs.SaveFileToPick = path;
        try
        {
            await _vm.ExportCsvCommand.ExecuteAsync(null);

            var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
            Assert.EndsWith(",Điểm SEO", lines[0]);
            Assert.EndsWith(",70", lines[1]);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
