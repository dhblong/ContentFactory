using ContentFactory.Crawler.Application;
using ContentFactory.SeoAudit.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>In-memory crawl history.</summary>
internal sealed class FakeCrawlHistory : ICrawlHistory
{
    public Dictionary<Guid, (CrawlRunInfo Run, List<CrawledPage> Pages)> Runs { get; } = [];

    public Exception? SaveError { get; set; }

    public List<Guid> Deleted { get; } = [];

    public Task SaveAsync(CrawlRunInfo run, CrawlResults results, CancellationToken ct)
    {
        if (SaveError is { } error)
        {
            throw error;
        }

        Runs[run.Id] = (run, [.. results.Pages]);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<CrawlRunInfo>> ListAsync(string host, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CrawlRunInfo>>([.. Runs.Values.Select(r => r.Run).Where(r => r.Host == host).OrderByDescending(r => r.StartedAt)]);

    public Task<IReadOnlyList<CrawledPage>> LoadPagesAsync(Guid runId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CrawledPage>>(Runs.TryGetValue(runId, out var r) ? r.Pages : []);

    public Task DeleteAsync(Guid runId, CancellationToken ct)
    {
        Deleted.Add(runId);
        Runs.Remove(runId);
        return Task.CompletedTask;
    }

    /// <summary>Adds a saved run of https://a.com made of <paramref name="pages"/>.</summary>
    public CrawlRunInfo Seed(DateTimeOffset startedAt, CrawlRunStatus status, IEnumerable<CrawledPage> pages, CrawlOptions? options = null)
    {
        var results = new CrawlResults();
        results.AddRange(pages);
        var run = new CrawlRunInfo(Guid.NewGuid(), "a.com", new Uri("https://a.com/"), options ?? new CrawlOptions(), status, null,
            startedAt, startedAt.AddMinutes(1), CrawlRunStats.From(results));
        Runs[run.Id] = (run, [.. results.Pages]);
        return run;
    }
}

/// <summary>In-memory SEO history.</summary>
internal sealed class FakeSeoHistory : ISeoHistory
{
    public Dictionary<string, Dictionary<string, string>> Keywords { get; } = [];

    public Dictionary<Guid, List<PageAudit>> Audits { get; } = [];

    public Exception? SaveError { get; set; }

    public List<Guid> Deleted { get; } = [];

    public List<(Guid Source, PageAudit Audit)> Replaced { get; } = [];

    public Task<IReadOnlyDictionary<string, string>> LoadKeywordsAsync(string host, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, string>>(Keywords.TryGetValue(host, out var k) ? new Dictionary<string, string>(k) : new Dictionary<string, string>());

    public Task SetKeywordAsync(string host, string urlHash, string? keyword, CancellationToken ct)
    {
        var map = Keywords.TryGetValue(host, out var k) ? k : Keywords[host] = [];
        if (string.IsNullOrWhiteSpace(keyword))
        {
            map.Remove(urlHash);
        }
        else
        {
            map[urlHash] = keyword.Trim();
        }

        return Task.CompletedTask;
    }

    public Task SaveAsync(string sourceType, Guid sourceId, IReadOnlyList<PageAudit> audits, CancellationToken ct)
    {
        if (SaveError is { } error)
        {
            throw error;
        }

        Audits[sourceId] = [.. audits];
        return Task.CompletedTask;
    }

    public Task ReplaceAsync(string sourceType, Guid sourceId, PageAudit audit, CancellationToken ct)
    {
        Replaced.Add((sourceId, audit));
        var list = Audits.TryGetValue(sourceId, out var a) ? a : Audits[sourceId] = [];
        list.RemoveAll(x => x.UrlHash == audit.UrlHash);
        list.Add(audit);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PageAudit>> LoadAsync(Guid sourceId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<PageAudit>>(Audits.TryGetValue(sourceId, out var a) ? [.. a] : []);

    public Task<IReadOnlyDictionary<Guid, SeoSummary>> LoadSummariesAsync(IReadOnlyCollection<Guid> sourceIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SeoSummary>>(sourceIds.Where(Audits.ContainsKey)
            .ToDictionary(id => id, id => SeoSummary.From([.. Audits[id].Select(a => (a.Report.Score, a.Report.RulesVersion))])));

    public Task DeleteAsync(Guid sourceId, CancellationToken ct)
    {
        Deleted.Add(sourceId);
        Audits.Remove(sourceId);
        return Task.CompletedTask;
    }

    public void Seed(Guid sourceId, params (string Path, int Score)[] scores) =>
        Audits[sourceId] = [.. scores.Select(s => new PageAudit("https://a.com" + s.Path, CrawlKeys.UrlHash(new Uri("https://a.com" + s.Path)), FakeAuditor.Report(s.Score)))];
}

/// <summary>Scores by URL path (default 70) and records the keyword each page was scored with.</summary>
internal sealed class FakeAuditor : ISeoAuditor
{
    public Dictionary<string, int> Scores { get; } = [];

    public Dictionary<string, string?> KeywordsUsed { get; } = [];

    public Dictionary<string, IReadOnlyList<string>?> LsiUsed { get; } = [];

    public int RulesVersion { get; set; } = 1;

    public SeoReport Audit(Uri url, string html, string? keyword, IReadOnlyList<string>? lsi = null)
    {
        lock (KeywordsUsed)
        {
            KeywordsUsed[url.AbsolutePath] = keyword;
            LsiUsed[url.AbsolutePath] = lsi;
        }

        return Report(Scores.GetValueOrDefault(url.AbsolutePath, 70), keyword, RulesVersion);
    }

    public static SeoReport Report(int score, string? keyword = "kw", int rulesVersion = 1) => new(keyword ?? "H1 tạm", keyword is null, score, rulesVersion,
    [
        SeoCheckCatalog.Describe("TITLE_LENGTH", score >= 80 ? SeoCheckResult.Pass : SeoCheckResult.Fail, "Title"),
        SeoCheckCatalog.Describe("SINGLE_H1", SeoCheckResult.Pass, "H1"),
    ]);
}

internal sealed class FakePageFetcher : IPageFetcher
{
    public FetchResult Result { get; set; } = new(200, "text/html", null, "<html></html>", false, 5, null);

    public List<Uri> Fetched { get; } = [];

    public Task<FetchResult> FetchAsync(Uri url, CancellationToken ct)
    {
        Fetched.Add(url);
        return Task.FromResult(Result);
    }
}

internal static class CrawlerVm
{
    public static CrawlerViewModel Create(
        ICrawler crawler,
        ContentFactory.Campaigns.Application.ICampaignService campaigns,
        Services.IDialogService dialogs,
        FakeCrawlHistory? crawls = null,
        FakeSeoHistory? seo = null,
        FakeAuditor? auditor = null,
        FakePageFetcher? fetcher = null,
        FakeKeywordService? keywords = null) =>
        new(crawler, fetcher ?? new FakePageFetcher(), auditor ?? new FakeAuditor(), new CrawlArchive(crawls ?? new FakeCrawlHistory(), seo ?? new FakeSeoHistory()),
            campaigns, keywords ?? new FakeKeywordService(), dialogs, TimeProvider.System);
}
