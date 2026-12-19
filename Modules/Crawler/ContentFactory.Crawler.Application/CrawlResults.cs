namespace ContentFactory.Crawler.Application;

/// <summary>
/// The pages of one crawl with what is derived from all of them together: duplicate titles and inlinks.
/// Not thread-safe: fill it from one thread (the UI thread, in batches).
/// </summary>
public sealed class CrawlResults
{
    private readonly List<CrawledPage> _pages = [];
    private readonly Dictionary<string, CrawledPage> _byUrl = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _titleCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Uri>> _inlinks = new(StringComparer.Ordinal);

    public IReadOnlyList<CrawledPage> Pages => _pages;

    public void AddRange(IEnumerable<CrawledPage> pages)
    {
        foreach (var page in pages)
        {
            _pages.Add(page);
            _byUrl[page.Url.AbsoluteUri] = page;
            if (page.IsHtmlOk && TitleKey(page) is { } title)
            {
                _titleCounts[title] = _titleCounts.GetValueOrDefault(title) + 1;
            }

            foreach (var target in page.InternalLinks.Select(l => l.AbsoluteUri).Distinct().Where(t => t != page.Url.AbsoluteUri))
            {
                if (!_inlinks.TryGetValue(target, out var sources))
                {
                    _inlinks[target] = sources = [];
                }

                sources.Add(page.Url);
            }
        }
    }

    public void Clear()
    {
        _pages.Clear();
        _byUrl.Clear();
        _titleCounts.Clear();
        _inlinks.Clear();
    }

    public CrawledPage? Find(Uri url) => _byUrl.GetValueOrDefault(url.AbsoluteUri);

    /// <summary>Pages linking to <paramref name="url"/>, each once, in crawl order.</summary>
    public IReadOnlyList<Uri> InlinksOf(Uri url) => _inlinks.TryGetValue(url.AbsoluteUri, out var sources) ? sources : [];

    public int Count(PageIssue issue) => _pages.Count(p => IssuesOf(p).HasFlag(issue));

    public PageIssue IssuesOf(CrawledPage page)
    {
        if (page.StatusCode is null or >= 400)
        {
            return PageIssue.Error;
        }

        if (page.StatusCode is >= 300 and < 400)
        {
            return PageIssue.Redirect;
        }

        if (!page.IsHtmlOk)
        {
            return PageIssue.None;
        }

        var issues = PageIssue.None;
        if (TitleKey(page) is not { } title)
        {
            issues |= PageIssue.MissingTitle;
        }
        else if (_titleCounts.GetValueOrDefault(title) > 1)
        {
            issues |= PageIssue.DuplicateTitle;
        }

        if (string.IsNullOrWhiteSpace(page.MetaDescription))
        {
            issues |= PageIssue.MissingMeta;
        }

        if (!page.Headings.Any(h => h.Level == 1))
        {
            issues |= PageIssue.MissingH1;
        }

        if (page.Noindex)
        {
            issues |= PageIssue.Noindex;
        }

        return issues;
    }

    private static string? TitleKey(CrawledPage page) =>
        string.IsNullOrWhiteSpace(page.Title) ? null : page.Title.Trim();
}
