using ContentFactory.Crawler.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.History.IntegrationTests;

public sealed class CrawlHistoryTests(MariaDbFixture db)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static CrawledPage Page(string path, int? status = 200, string? title = null, params string[] links) =>
        new(new Uri("https://a.com" + path), 1, status, status is null ? "Không kết nối được" : null, 42, status is null ? null : "text/html; charset=utf-8",
            title ?? "Đèn ngủ " + path, status is null ? null : "Mô tả 😀", [new Heading(1, "H1 " + path), new Heading(2, "Phần, \"hai\"")],
            "https://a.com" + path, false, 321, status is >= 300 and < 400 ? new Uri("https://a.com/target") : null,
            [.. links.Select(l => new Uri("https://a.com" + l))]);

    private static CrawlRunInfo Run(CrawlResults results, DateTimeOffset started, string host = "a.com", CrawlRunStatus status = CrawlRunStatus.Completed) =>
        new(Guid.NewGuid(), host, new Uri($"https://{host}/"), new CrawlOptions(100, 3, 4, 200, false), status, status == CrawlRunStatus.Failed ? "Lỗi x" : null,
            started, started.AddMinutes(2), CrawlRunStats.From(results));

    private static CrawlResults Results(params CrawledPage[] pages)
    {
        var results = new CrawlResults();
        results.AddRange(pages);
        return results;
    }

    [Fact]
    public async Task Saved_run_lists_and_loads_back_with_pages_and_links_in_crawl_order()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ICrawlHistory>();
        var results = Results(Page("/", links: ["/b", "/a", "/b"]), Page("/b", links: ["/"]), Page("/a", status: 404), Page("/down", status: null), Page("/r", status: 301));
        var run = Run(results, new DateTimeOffset(2026, 12, 19, 8, 30, 15, 123, TimeSpan.Zero));

        await history.SaveAsync(run, results, Ct);

        var listed = Assert.Single(await history.ListAsync("a.com", Ct));
        Assert.Equal(run, listed);
        var pages = await history.LoadPagesAsync(run.Id, Ct);
        Assert.Equal(["/", "/b", "/a", "/down", "/r"], pages.Select(p => p.Url.AbsolutePath));
        Assert.Equal(["https://a.com/b", "https://a.com/a"], pages[0].InternalLinks.Select(l => l.AbsoluteUri));
        var first = pages[0];
        var original = results.Pages[0];
        Assert.Equal((original.Title, original.MetaDescription, original.Canonical, original.WordCount, original.ResponseMs, original.ContentType, original.Depth),
            (first.Title, first.MetaDescription, first.Canonical, first.WordCount, first.ResponseMs, first.ContentType, first.Depth));
        Assert.Equal(original.Headings, first.Headings);
        Assert.Equal((null, "Không kết nối được"), (pages[3].StatusCode, pages[3].Error));
        Assert.Equal(new Uri("https://a.com/target"), pages[4].RedirectTo);
    }

    [Fact]
    public async Task Runs_are_listed_per_host_newest_first()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ICrawlHistory>();
        var results = Results(Page("/"));
        var older = Run(results, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), status: CrawlRunStatus.Stopped);
        var newer = Run(results, new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), status: CrawlRunStatus.Failed);
        var other = Run(results, new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), host: "b.com");

        await history.SaveAsync(older, results, Ct);
        await history.SaveAsync(newer, results, Ct);
        await history.SaveAsync(other, results, Ct);

        Assert.Equal([newer, older], await history.ListAsync("a.com", Ct));
        Assert.Equal([other], await history.ListAsync("b.com", Ct));
        Assert.Empty(await history.ListAsync("c.com", Ct));
    }

    [Fact]
    public async Task Deleting_a_run_removes_its_pages_and_links_only()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ICrawlHistory>();
        var results = Results(Page("/", links: ["/a"]), Page("/a"));
        var keep = Run(results, new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        var drop = Run(results, new DateTimeOffset(2026, 12, 19, 9, 0, 0, TimeSpan.Zero));
        await history.SaveAsync(keep, results, Ct);
        await history.SaveAsync(drop, results, Ct);

        await history.DeleteAsync(drop.Id, Ct);

        Assert.Equal([keep], await history.ListAsync("a.com", Ct));
        Assert.Empty(await history.LoadPagesAsync(drop.Id, Ct));
        Assert.Equal(2, (await history.LoadPagesAsync(keep.Id, Ct)).Count);
    }

    [Fact]
    public async Task Over_long_text_is_cut_instead_of_failing_the_save()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ICrawlHistory>();
        var results = Results(Page("/", title: new string('t', 1500)) with { MetaDescription = new string('m', 3000), Error = new string('e', 2000) });
        var run = Run(results, DateTimeOffset.UtcNow);

        await history.SaveAsync(run, results, Ct);

        var page = Assert.Single(await history.LoadPagesAsync(run.Id, Ct));
        Assert.Equal((1000, 2000, 1000), (page.Title!.Length, page.MetaDescription!.Length, page.Error!.Length));
    }

    [Fact]
    public async Task A_large_run_saves_in_batches()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ICrawlHistory>();
        var pages = Enumerable.Range(0, 1200).Select(i => Page($"/p{i}", links: [.. Enumerable.Range(0, 20).Select(j => $"/p{(i + j) % 1200}")])).ToArray();
        var results = Results(pages);
        var run = Run(results, DateTimeOffset.UtcNow);

        await history.SaveAsync(run, results, Ct);

        var loaded = await history.LoadPagesAsync(run.Id, Ct);
        Assert.Equal(1200, loaded.Count);
        Assert.Equal(20, loaded[700].InternalLinks.Count);
    }
}
