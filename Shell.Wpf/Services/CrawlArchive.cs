using ContentFactory.Crawler.Application;
using ContentFactory.SeoAudit.Application;

namespace ContentFactory.Shell.Wpf.Services;

/// <summary>A saved crawl with the SEO summary of its pages (null when none was saved).</summary>
public sealed record SavedRun(CrawlRunInfo Run, SeoSummary? Seo);

/// <summary>
/// Keeps a crawl and its SEO scores together although they live in two independent modules:
/// it saves, loads and deletes both, and is the only place that knows the run id is the SEO source id.
/// Pages are matched across the two by <see cref="CrawlKeys.UrlHash"/>; reports are keyed by the page's absolute URL.
/// </summary>
public sealed class CrawlArchive(ICrawlHistory crawls, ISeoHistory seo)
{
    /// <summary>Saves both or neither: when the scores fail to save, the crawl just saved is removed again.</summary>
    public async Task SaveAsync(CrawlRunInfo run, CrawlResults results, IReadOnlyDictionary<string, SeoReport> reports, CancellationToken ct)
    {
        await crawls.SaveAsync(run, results, ct);
        try
        {
            List<PageAudit> audits =
            [
                .. results.Pages
                    .Where(p => reports.ContainsKey(p.Url.AbsoluteUri))
                    .Select(p => new PageAudit(p.Url.AbsoluteUri, CrawlKeys.UrlHash(p.Url), reports[p.Url.AbsoluteUri])),
            ];
            await seo.SaveAsync(SeoSources.Crawl, run.Id, audits, ct);
        }
        catch
        {
            await crawls.DeleteAsync(run.Id, CancellationToken.None);
            throw;
        }
    }

    /// <summary>The website's saved runs, newest first.</summary>
    public async Task<IReadOnlyList<SavedRun>> ListAsync(string host, CancellationToken ct)
    {
        var runs = await crawls.ListAsync(host, ct);
        var summaries = await seo.LoadSummariesAsync([.. runs.Select(r => r.Id)], ct);
        return [.. runs.Select(r => new SavedRun(r, summaries.GetValueOrDefault(r.Id)))];
    }

    public async Task<(IReadOnlyList<CrawledPage> Pages, IReadOnlyDictionary<string, SeoReport> Reports)> LoadAsync(Guid runId, CancellationToken ct)
    {
        var pages = await crawls.LoadPagesAsync(runId, ct);
        var audits = await seo.LoadAsync(runId, ct);
        return (pages, audits.DistinctBy(a => a.Url).ToDictionary(a => a.Url, a => a.Report, StringComparer.Ordinal));
    }

    /// <summary>Removes the crawl first: if the scores then fail to go, they are merely orphaned and never shown.</summary>
    public async Task DeleteAsync(Guid runId, CancellationToken ct)
    {
        await crawls.DeleteAsync(runId, ct);
        await seo.DeleteAsync(runId, ct);
    }

    public Task<IReadOnlyDictionary<string, string>> LoadKeywordsAsync(string host, CancellationToken ct) => seo.LoadKeywordsAsync(host, ct);

    public Task SetKeywordAsync(Uri page, string? keyword, CancellationToken ct) =>
        seo.SetKeywordAsync(CrawlKeys.Host(page), CrawlKeys.UrlHash(page), keyword, ct);

    public Task ReplaceAuditAsync(Guid runId, Uri page, SeoReport report, CancellationToken ct) =>
        seo.ReplaceAsync(SeoSources.Crawl, runId, new PageAudit(page.AbsoluteUri, CrawlKeys.UrlHash(page), report), ct);
}
