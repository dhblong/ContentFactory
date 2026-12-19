using ContentFactory.BuildingBlocks.Hashing;

namespace ContentFactory.Crawler.Application;

public enum CrawlRunStatus
{
    Completed,
    Stopped,
    Failed,
}

/// <summary>Website-level figures of one crawl, kept with the run so runs compare without reloading their pages.</summary>
public sealed record CrawlRunStats(
    int Pages,
    int AvgResponseMs,
    int Errors,
    int Redirects,
    int MissingTitle,
    int DuplicateTitle,
    int MissingMeta,
    int MissingH1,
    int Noindex)
{
    public static CrawlRunStats From(CrawlResults results)
    {
        var pages = results.Pages;
        return new CrawlRunStats(
            pages.Count,
            pages.Count == 0 ? 0 : (int)Math.Round(pages.Average(p => p.ResponseMs), MidpointRounding.AwayFromZero),
            results.Count(PageIssue.Error),
            results.Count(PageIssue.Redirect),
            results.Count(PageIssue.MissingTitle),
            results.Count(PageIssue.DuplicateTitle),
            results.Count(PageIssue.MissingMeta),
            results.Count(PageIssue.MissingH1),
            results.Count(PageIssue.Noindex));
    }
}

/// <summary>One saved crawl. <paramref name="Host"/> is <see cref="CrawlKeys.Host"/> of the start URL.</summary>
public sealed record CrawlRunInfo(
    Guid Id,
    string Host,
    Uri StartUrl,
    CrawlOptions Options,
    CrawlRunStatus Status,
    string? Error,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    CrawlRunStats Stats);

/// <summary>The keys other modules use to refer to a crawled website and page without depending on the crawler.</summary>
public static class CrawlKeys
{
    private static readonly Sha256ContentHasher Hasher = new();

    /// <summary>The website a URL belongs to: host in lowercase without "www.".</summary>
    public static string Host(Uri url)
    {
        var host = url.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>SHA-256 (hex) of the page's absolute URL: the key that matches a page across crawls and modules.</summary>
    public static string UrlHash(Uri url) => Hasher.Hash(url.AbsoluteUri);
}
