namespace ContentFactory.Crawler.Domain;

/// <summary>The website being crawled: the start URL's host, with or without "www.", over http or https.</summary>
public sealed class CrawlScope(Uri start)
{
    private readonly string _host = BareHost(start);

    public bool Contains(Uri url) =>
        CrawlUrl.IsWeb(url) && string.Equals(BareHost(url), _host, StringComparison.OrdinalIgnoreCase);

    private static string BareHost(Uri url) =>
        url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host;
}
