using ContentFactory.SeoAudit.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.History.IntegrationTests;

public sealed class SeoHistoryTests(MariaDbFixture db)
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private static PageAudit Audit(string path, int score, string? keyword = "đèn ngủ", bool guess = false, SeoCheckResult title = SeoCheckResult.Pass) =>
        new("https://a.com" + path, path.PadLeft(64, 'h'), new SeoReport(keyword, guess, score, 1,
        [
            SeoCheckCatalog.Describe("KW_IN_TITLE", SeoCheckResult.NotApplicable, "Chưa có từ khóa chính."),
            SeoCheckCatalog.Describe("TITLE_LENGTH", title, "Title dài 45 ký tự."),
        ]));

    [Fact]
    public async Task Saved_audits_load_back_with_their_checks_and_a_summary()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ISeoHistory>();
        var source = Guid.NewGuid();
        PageAudit[] audits = [Audit("/a", 90), Audit("/b", 60, keyword: null), Audit("/c", 30, guess: true, title: SeoCheckResult.Fail)];

        await history.SaveAsync(SeoSources.Crawl, source, audits, Ct);

        var loaded = await history.LoadAsync(source, Ct);
        Assert.Equal(audits.Select(a => (a.Url, a.UrlHash, a.Report.Keyword, a.Report.KeywordIsGuess, a.Report.Score, a.Report.RulesVersion)),
            loaded.OrderBy(a => a.Url).Select(a => (a.Url, a.UrlHash, a.Report.Keyword, a.Report.KeywordIsGuess, a.Report.Score, a.Report.RulesVersion)));
        var c = loaded.Single(a => a.Url.EndsWith("/c", StringComparison.Ordinal));
        Assert.Equal(audits[2].Report.Checks, c.Report.Checks);
        Assert.Equal("Cơ bản", c.Report.Checks[1].Group);

        var summary = (await history.LoadSummariesAsync([source, Guid.NewGuid()], Ct))[source];
        Assert.Equal(new SeoSummary(60, 1, 1, 1, 1), summary);
    }

    [Fact]
    public async Task Replacing_one_audit_updates_it_and_the_summary()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ISeoHistory>();
        var source = Guid.NewGuid();
        await history.SaveAsync(SeoSources.Crawl, source, [Audit("/a", 90), Audit("/b", 30)], Ct);

        await history.ReplaceAsync(SeoSources.Crawl, source, Audit("/b", 70, keyword: "mới"), Ct);

        var b = (await history.LoadAsync(source, Ct)).Single(a => a.Url.EndsWith("/b", StringComparison.Ordinal));
        Assert.Equal((70, "mới"), (b.Report.Score, b.Report.Keyword));
        Assert.Equal(new SeoSummary(80, 1, 1, 0, 1), (await history.LoadSummariesAsync([source], Ct))[source]);
    }

    [Fact]
    public async Task Deleting_a_source_removes_its_audits_and_summary_only()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ISeoHistory>();
        var keep = Guid.NewGuid();
        var drop = Guid.NewGuid();
        await history.SaveAsync(SeoSources.Crawl, keep, [Audit("/a", 90)], Ct);
        await history.SaveAsync(SeoSources.Crawl, drop, [Audit("/a", 50)], Ct);

        await history.DeleteAsync(drop, Ct);

        Assert.Empty(await history.LoadAsync(drop, Ct));
        Assert.Single(await history.LoadAsync(keep, Ct));
        Assert.Equal([keep], (await history.LoadSummariesAsync([keep, drop], Ct)).Keys);
    }

    [Fact]
    public async Task Keywords_are_kept_per_host_and_page_and_cleared_with_empty_text()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ISeoHistory>();
        var hash = new string('a', 64);

        await history.SetKeywordAsync("a.com", hash, "đèn ngủ", Ct);
        await history.SetKeywordAsync("a.com", hash, "đèn ngủ gỗ", Ct);
        await history.SetKeywordAsync("b.com", hash, "khác", Ct);

        var keywords = await history.LoadKeywordsAsync("a.com", Ct);
        Assert.Single(keywords);
        Assert.Equal("đèn ngủ gỗ", keywords[hash]);

        await history.SetKeywordAsync("a.com", hash, "  ", Ct);

        Assert.Empty(await history.LoadKeywordsAsync("a.com", Ct));
        Assert.Single(await history.LoadKeywordsAsync("b.com", Ct));
    }

    [Fact]
    public async Task A_large_save_with_long_details_works()
    {
        var history = (await db.RequireEmptyAsync()).GetRequiredService<ISeoHistory>();
        var source = Guid.NewGuid();
        var audits = Enumerable.Range(0, 1500).Select(i => new PageAudit($"https://a.com/p{i}", i.ToString("D64"), new SeoReport("kw", false, i % 101, 1,
            [SeoCheckCatalog.Describe("TITLE_LENGTH", SeoCheckResult.Warn, new string('x', 900))]))).ToList();

        await history.SaveAsync(SeoSources.Crawl, source, audits, Ct);

        var loaded = await history.LoadAsync(source, Ct);
        Assert.Equal(1500, loaded.Count);
        Assert.Equal(500, loaded[0].Report.Checks[0].Detail.Length);
    }
}
