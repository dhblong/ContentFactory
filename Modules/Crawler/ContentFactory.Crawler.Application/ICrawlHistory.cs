namespace ContentFactory.Crawler.Application;

/// <summary>Saved crawls, so a website can be crawled again and compared with an earlier run.</summary>
public interface ICrawlHistory
{
    /// <summary>Saves a finished run with every page and its internal links, in one transaction.</summary>
    Task SaveAsync(CrawlRunInfo run, CrawlResults results, CancellationToken ct);

    /// <summary>The website's runs, newest first.</summary>
    Task<IReadOnlyList<CrawlRunInfo>> ListAsync(string host, CancellationToken ct);

    /// <summary>The pages of a run in crawl order, with their internal links; empty when the run does not exist.</summary>
    Task<IReadOnlyList<CrawledPage>> LoadPagesAsync(Guid runId, CancellationToken ct);

    Task DeleteAsync(Guid runId, CancellationToken ct);
}
