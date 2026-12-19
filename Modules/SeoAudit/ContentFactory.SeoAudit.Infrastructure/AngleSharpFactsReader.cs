using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ContentFactory.SeoAudit.Application;
using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Infrastructure;

/// <summary>
/// Reads the SEO facts of a page. Content, images and links come from the main content only (main → article → body,
/// without scripts, menus, header, footer and sidebars), as SEO plugins score the article rather than the template.
/// </summary>
public sealed class AngleSharpFactsReader : IHtmlFactsReader
{
    private static readonly string[] NotContent = ["script", "style", "noscript", "template", "nav", "header", "footer", "aside"];

    public PageFacts Read(Uri url, string html)
    {
        var document = new HtmlParser().ParseDocument(html);
        var baseUrl = document.QuerySelector("base[href]")?.GetAttribute("href") is { } baseHref && Uri.TryCreate(url, baseHref, out var b) ? b : url;

        var root = document.QuerySelector("main") ?? document.QuerySelector("article") ?? document.Body ?? document.DocumentElement;
        foreach (var element in root.QuerySelectorAll(string.Join(',', NotContent)).ToList())
        {
            element.Remove();
        }

        var (internalLinks, externalLinks) = CountLinks(root, baseUrl, url);
        return new PageFacts(
            url,
            Clean(document.Head?.QuerySelector("title")?.TextContent),
            Clean(Meta(document, "description")),
            [.. document.QuerySelectorAll("h1").Select(h => Clean(h.TextContent)).OfType<string>()],
            [.. document.QuerySelectorAll("h2, h3").Select(h => Clean(h.TextContent)).OfType<string>()],
            Text(root),
            [.. root.QuerySelectorAll("p").Select(p => KeywordText.CountWords(Text(p)))],
            [.. root.QuerySelectorAll("img").Select(i => i.GetAttribute("alt"))],
            internalLinks,
            externalLinks,
            Clean(document.QuerySelector("link[rel='canonical' i]")?.GetAttribute("href")),
            Meta(document, "robots")?.Contains("noindex", StringComparison.OrdinalIgnoreCase) == true);
    }

    private static string? Meta(IDocument document, string name) =>
        document.QuerySelectorAll("meta[name]")
            .FirstOrDefault(m => string.Equals(m.GetAttribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.GetAttribute("content");

    // Text nodes joined by spaces, so "<div>a</div><div>b</div>" reads as two words.
    private static string Text(INode node) =>
        string.Join(' ', node.GetDescendants().OfType<IText>().Select(t => t.Data.Trim()).Where(t => t.Length > 0))
            .Replace(" .", ".", StringComparison.Ordinal);

    private static (int Internal, int External) CountLinks(IElement root, Uri baseUrl, Uri page)
    {
        int inside = 0, outside = 0;
        foreach (var href in root.QuerySelectorAll("a[href]").Select(a => a.GetAttribute("href")!.Trim()))
        {
            if (href.Length == 0 || href.StartsWith('#') || !Uri.TryCreate(baseUrl, href, out var target)
                || (target.Scheme != Uri.UriSchemeHttp && target.Scheme != Uri.UriSchemeHttps))
            {
                continue;
            }

            if (SameSite(target, page))
            {
                inside++;
            }
            else
            {
                outside++;
            }
        }

        return (inside, outside);
    }

    private static bool SameSite(Uri a, Uri b) => string.Equals(Host(a), Host(b), StringComparison.OrdinalIgnoreCase);

    private static string Host(Uri url) => url.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? url.Host[4..] : url.Host;

    private static string? Clean(string? text)
    {
        var normalized = KeywordText.Normalize(text);
        return normalized.Length == 0 ? null : string.Join(' ', text!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
