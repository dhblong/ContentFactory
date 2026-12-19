namespace ContentFactory.Crawler.Application;

/// <summary>SEO problems found on a page; the crawler page has one filter tab per value.</summary>
[Flags]
public enum PageIssue
{
    None = 0,
    Error = 1,
    Redirect = 2,
    MissingTitle = 4,
    DuplicateTitle = 8,
    MissingMeta = 16,
    MissingH1 = 32,
    Noindex = 64,
}
