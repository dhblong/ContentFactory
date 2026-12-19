using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ContentFactory.Crawler.Application;
using ContentFactory.Crawler.Domain;

namespace ContentFactory.Crawler.Infrastructure;

public sealed class AngleSharpHtmlAnalyzer : IHtmlAnalyzer
{
    private static readonly char[] Whitespace = [' ', '\t', '\r', '\n', '\f', '\u00A0'];

    public PageAnalysis Analyze(Uri pageUrl, string html)
    {
        var document = new HtmlParser().ParseDocument(html);
        var baseUrl = CrawlUrl.Resolve(pageUrl, document.QuerySelector("base[href]")?.GetAttribute("href")) ?? pageUrl;

        var links = document.QuerySelectorAll("a[href]")
            .Select(a => CrawlUrl.Resolve(baseUrl, a.GetAttribute("href")))
            .OfType<Uri>()
            .DistinctBy(u => u.AbsoluteUri)
            .ToList();

        return new PageAnalysis(
            NullIfBlank(document.Title),
            NullIfBlank(Meta(document, "description")),
            [.. document.QuerySelectorAll("h1, h2, h3").Select(h => new Heading(h.LocalName[1] - '0', Collapse(h.TextContent)))],
            CrawlUrl.Resolve(baseUrl, document.QuerySelector("link[rel~=canonical i][href]")?.GetAttribute("href"))?.AbsoluteUri,
            Meta(document, "robots")?.Contains("noindex", StringComparison.OrdinalIgnoreCase) == true,
            CountWords(document),
            links);
    }

    private static string? Meta(IDocument document, string name) =>
        document.QuerySelectorAll("meta[name][content]")
            .FirstOrDefault(m => string.Equals(m.GetAttribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.GetAttribute("content");

    private static int CountWords(IDocument document)
    {
        if (document.Body is not { } body)
        {
            return 0;
        }

        foreach (var hidden in body.QuerySelectorAll("script, style, noscript, template").ToList())
        {
            hidden.Remove();
        }

        return body.TextContent.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static string Collapse(string text) =>
        string.Join(' ', text.Split(Whitespace, StringSplitOptions.RemoveEmptyEntries));

    private static string? NullIfBlank(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : Collapse(text);
}
