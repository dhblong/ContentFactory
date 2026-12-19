using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Crawler.Application;

public interface ICrawler
{
    /// <summary>
    /// Crawls the start URL's website and reports each page through <paramref name="onPage"/>, which may run on a background thread.
    /// Cancelling stops the crawl and still succeeds: the pages already reported stand.
    /// <paramref name="onHtml"/>, when given, receives each working HTML page with its HTML just before the page is reported
    /// (on the same background thread); an exception from it is ignored so it cannot lose the page.
    /// </summary>
    Task<Result> RunAsync(
        Uri start, CrawlOptions options, Action<CrawledPage> onPage, CrawlControl control, CancellationToken ct, Action<CrawledPage, string>? onHtml = null);
}
