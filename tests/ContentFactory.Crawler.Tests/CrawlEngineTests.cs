using System.Collections.Concurrent;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Crawler.Tests;

public sealed class CrawlEngineTests
{
    private static readonly CrawlOptions Fast = new(DelayMs: 0, RespectRobots: false);

    private static async Task<(List<CrawledPage> Pages, ContentFactory.BuildingBlocks.Results.Result Result)> Run(
        FakeSite site, CrawlOptions? options = null, string start = "https://a.com/", CrawlControl? control = null, CancellationToken? ct = null)
    {
        var pages = new ConcurrentQueue<CrawledPage>();
        var result = await new CrawlEngine(site, site).RunAsync(new Uri(start), options ?? Fast, pages.Enqueue, control ?? new CrawlControl(), ct ?? TestContext.Current.CancellationToken);
        return ([.. pages], result);
    }

    private static string Path(CrawledPage p) => p.Url.AbsolutePath;

    [Fact]
    public async Task Html_hook_sees_each_working_html_page_before_it_is_reported()
    {
        var site = new FakeSite().Page("https://a.com/", "/a", "/gone", "/moved", "/file.pdf").Page("https://a.com/a")
            .Redirect("https://a.com/moved", "https://a.com/a")
            .Respond("https://a.com/file.pdf", new FetchResult(200, "application/pdf", null, null, false, 1, null));
        site.BrokenHtml.Add("https://a.com/a");
        var events = new ConcurrentQueue<string>();

        await new CrawlEngine(site, site).RunAsync(new Uri("https://a.com/"), Fast with { Threads = 1 }, p => events.Enqueue("page " + p.Url.AbsolutePath),
            new CrawlControl(), TestContext.Current.CancellationToken, (p, html) => events.Enqueue($"html {p.Url.AbsolutePath} {html.Length > 0}"));

        Assert.Equal(["html / True", "page /", "page /a", "page /gone", "page /moved", "page /file.pdf"], events);
    }

    [Fact]
    public async Task A_failing_html_hook_does_not_lose_the_page()
    {
        var site = new FakeSite().Page("https://a.com/", "/a").Page("https://a.com/a");
        var pages = new ConcurrentQueue<CrawledPage>();

        var result = await new CrawlEngine(site, site).RunAsync(new Uri("https://a.com/"), Fast, pages.Enqueue, new CrawlControl(),
            TestContext.Current.CancellationToken, (_, _) => throw new InvalidOperationException("hook boom"));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public async Task Crawls_internal_links_breadth_first_with_depth()
    {
        var site = new FakeSite().Page("https://a.com/", "/a", "/b").Page("https://a.com/a", "/c").Page("https://a.com/b").Page("https://a.com/c");

        var (pages, result) = await Run(site, Fast with { Threads = 1 });

        Assert.True(result.IsSuccess);
        Assert.Equal(["/", "/a", "/b", "/c"], pages.Select(Path));
        Assert.Equal([0, 1, 1, 2], pages.Select(p => p.Depth));
        Assert.Equal("T /a", pages[1].Title);
        Assert.Equal(["https://a.com/c"], pages[1].InternalLinks.Select(u => u.AbsoluteUri));
    }

    [Fact]
    public async Task Does_not_leave_the_host()
    {
        var site = new FakeSite().Page("https://a.com/", "https://other.com/x", "https://www.a.com/w").Page("https://www.a.com/w");

        var (pages, _) = await Run(site);

        Assert.DoesNotContain(site.Fetched, u => u.Contains("other.com", StringComparison.Ordinal));
        Assert.Contains(pages, p => p.Url.AbsoluteUri == "https://www.a.com/w");
        Assert.Equal(["https://www.a.com/w"], pages[0].InternalLinks.Select(u => u.AbsoluteUri));
    }

    [Fact]
    public async Task Stops_at_max_pages()
    {
        var site = new FakeSite().Page("https://a.com/", [.. Enumerable.Range(1, 9).Select(i => $"/p{i}")]);

        var (pages, _) = await Run(site, Fast with { MaxPages = 3 });

        Assert.Equal(3, pages.Count);
        Assert.Equal(3, site.Fetched.Count);
    }

    [Fact]
    public async Task Does_not_queue_links_beyond_max_depth()
    {
        var site = new FakeSite().Page("https://a.com/", "/a").Page("https://a.com/a", "/b");

        var (pages, _) = await Run(site, Fast with { MaxDepth = 0 });

        Assert.Equal(["/"], pages.Select(Path));
    }

    [Fact]
    public async Task Each_url_is_fetched_once()
    {
        var site = new FakeSite().Page("https://a.com/", "/a", "/b", "/#x").Page("https://a.com/a", "/", "/b").Page("https://a.com/b", "/a");

        var (pages, _) = await Run(site);

        Assert.Equal(3, pages.Count);
        Assert.Equal(3, site.Fetched.Distinct().Count());
        Assert.Equal(3, site.Fetched.Count);
    }

    [Fact]
    public async Task Redirect_is_recorded_and_target_crawled_once()
    {
        var site = new FakeSite().Page("https://a.com/", "/old").Redirect("https://a.com/old", "https://a.com/new").Redirect("https://a.com/new", "https://a.com/old");

        var (pages, _) = await Run(site, Fast with { Threads = 1 });

        Assert.Equal(["/", "/old", "/new"], pages.Select(Path));
        var old = pages[1];
        Assert.Equal(301, old.StatusCode);
        Assert.Equal("https://a.com/new", old.RedirectTo?.AbsoluteUri);
        Assert.Equal(1, pages[2].Depth);
    }

    [Fact]
    public async Task Redirect_to_another_host_is_recorded_not_followed()
    {
        var site = new FakeSite().Page("https://a.com/", "/go").Redirect("https://a.com/go", "https://b.com/");

        var (pages, _) = await Run(site);

        Assert.Equal(2, pages.Count);
        Assert.Equal("https://b.com/", pages[1].RedirectTo?.AbsoluteUri);
        Assert.DoesNotContain(site.Fetched, u => u.StartsWith("https://b.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Robots_disallowed_urls_are_skipped()
    {
        var site = new FakeSite().Page("https://a.com/", "/private/x", "/ok").Page("https://a.com/ok").Robots("User-agent: *\nDisallow: /private");

        var (pages, _) = await Run(site, Fast with { RespectRobots = true });

        Assert.Equal(["/", "/ok"], pages.Select(Path));
    }

    [Fact]
    public async Task Blocked_start_url_fails_with_message()
    {
        var site = new FakeSite().Page("https://a.com/").Robots("User-agent: *\nDisallow: /");

        var (pages, result) = await Run(site, Fast with { RespectRobots = true });

        Assert.True(result.IsFailure);
        Assert.Equal("URL bắt đầu bị robots.txt chặn.", result.Error.Message);
        Assert.Empty(pages);
    }

    [Fact]
    public async Task Robots_redirect_is_followed()
    {
        var site = new FakeSite().Page("http://a.com/", "/private", "/ok").Page("http://a.com/ok")
            .Redirect("http://a.com/robots.txt", "https://a.com/robots.txt")
            .Respond("https://a.com/robots.txt", new FetchResult(200, "text/plain", null, "User-agent: *\nDisallow: /private", false, 1, null));

        var (pages, _) = await Run(site, Fast with { RespectRobots = true }, start: "http://a.com/");

        Assert.Equal(["/", "/ok"], pages.Select(Path).Order());
    }

    [Fact]
    public async Task A_page_that_breaks_the_parser_becomes_an_error_row()
    {
        var site = new FakeSite().Page("https://a.com/", "/bad", "/ok").Page("https://a.com/bad").Page("https://a.com/ok");
        site.BrokenHtml.Add("https://a.com/bad");

        var (pages, result) = await Run(site);

        Assert.True(result.IsSuccess);
        Assert.Equal("Không đọc được HTML: parser boom", Assert.Single(pages, p => Path(p) == "/bad").Error);
        Assert.Contains(pages, p => Path(p) == "/ok");
    }

    [Fact]
    public async Task Robots_is_ignored_when_option_off()
    {
        var site = new FakeSite().Page("https://a.com/", "/private").Page("https://a.com/private").Robots("User-agent: *\nDisallow: /");

        var (pages, result) = await Run(site, Fast with { RespectRobots = false });

        Assert.True(result.IsSuccess);
        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public async Task Fetch_error_is_recorded_and_crawl_continues()
    {
        var site = new FakeSite().Page("https://a.com/", "/a", "/b").Page("https://a.com/b")
            .Respond("https://a.com/a", new FetchResult(null, null, null, null, false, 20000, "Hết thời gian chờ (20 giây)."));

        var (pages, _) = await Run(site);

        var failed = Assert.Single(pages, p => Path(p) == "/a");
        Assert.Null(failed.StatusCode);
        Assert.Equal("Hết thời gian chờ (20 giây).", failed.Error);
        Assert.Contains(pages, p => Path(p) == "/b");
    }

    [Fact]
    public async Task Non_html_pages_are_recorded_without_analysis()
    {
        var site = new FakeSite().Page("https://a.com/", "/f.pdf")
            .Respond("https://a.com/f.pdf", new FetchResult(200, "application/pdf", null, null, false, 3, null));

        var (pages, _) = await Run(site);

        var pdf = Assert.Single(pages, p => Path(p) == "/f.pdf");
        Assert.Equal("application/pdf", pdf.ContentType);
        Assert.Null(pdf.Title);
        Assert.False(pdf.IsHtmlOk);
    }

    [Fact]
    public async Task Never_runs_more_requests_than_threads()
    {
        var site = new FakeSite { HoldUntilInFlight = 2 }.Page("https://a.com/", [.. Enumerable.Range(1, 12).Select(i => $"/p{i}")]);

        var (pages, _) = await Run(site, Fast with { Threads = 2 });

        Assert.Equal(13, pages.Count);
        Assert.Equal(2, site.MaxInFlight);
    }

    [Fact]
    public async Task Stop_while_paused_ends_the_run()
    {
        var site = new FakeSite().Page("https://a.com/", "/a", "/b").Page("https://a.com/a").Page("https://a.com/b");
        var control = new CrawlControl();
        control.Pause();
        using var cts = new CancellationTokenSource();

        var run = Run(site, Fast, control: control, ct: cts.Token);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        await cts.CancelAsync();
        var (pages, result) = await run.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Empty(pages);
    }

    [Fact]
    public async Task Pause_holds_new_requests_until_resume()
    {
        var site = new FakeSite().Page("https://a.com/", "/a").Page("https://a.com/a");
        var control = new CrawlControl();
        control.Pause();

        var run = Run(site, Fast, control: control);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Empty(site.Fetched);
        Assert.True(control.IsPaused);

        control.Resume();
        var (pages, _) = await run.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        Assert.Equal(2, pages.Count);
    }

    [Fact]
    public async Task Stop_keeps_pages_already_crawled()
    {
        var site = new FakeSite().Page("https://a.com/", "/a").Page("https://a.com/a");
        using var cts = new CancellationTokenSource();
        var pages = new ConcurrentQueue<CrawledPage>();

        var result = await new CrawlEngine(site, site).RunAsync(new Uri("https://a.com/"), Fast with { Threads = 1 }, p =>
        {
            pages.Enqueue(p);
            cts.Cancel();
        }, new CrawlControl(), cts.Token);

        Assert.True(result.IsSuccess);
        Assert.Single(pages);
    }

    [Theory]
    [InlineData(0, 5, 2, 0)]
    [InlineData(10001, 5, 2, 0)]
    [InlineData(10, 21, 2, 0)]
    [InlineData(10, -1, 2, 0)]
    [InlineData(10, 5, 21, 0)]
    [InlineData(10, 5, 0, 0)]
    [InlineData(10, 5, 2, -1)]
    [InlineData(10, 5, 2, 10001)]
    public void Options_out_of_range_are_rejected(int maxPages, int maxDepth, int threads, int delay)
    {
        Assert.True(new CrawlOptions(maxPages, maxDepth, threads, delay).Validate().IsFailure);
    }

    [Fact]
    public void Default_options_are_valid()
    {
        var options = new CrawlOptions();

        Assert.True(options.Validate().IsSuccess);
        Assert.Equal((500, 5, 2, 500, true), (options.MaxPages, options.MaxDepth, options.Threads, options.DelayMs, options.RespectRobots));
    }
}
