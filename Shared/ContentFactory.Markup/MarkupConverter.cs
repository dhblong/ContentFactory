using AngleSharp.Html.Parser;
using Markdig;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using ReverseMarkdown;

namespace ContentFactory.Markup;

/// <summary>Markdig for Markdown → HTML, ReverseMarkdown for HTML → Markdown. Immutable after construction: share one instance.</summary>
public sealed class MarkupConverter : IMarkupConverter
{
    private const string BlockedUrl = "#";

    private static readonly string[] SafeSchemes = ["http", "https", "mailto"];

    // Dropped with everything inside them: their content is code or an embedded page, never article text.
    private const string DroppedTags = "script, style, iframe, noscript, object, embed, template";

    // Raw HTML is escaped (DisableHtml), so AI output cannot smuggle tags into a published page.
    private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseEmphasisExtras()
        .UseAutoLinks()
        .UseTaskLists()
        .DisableHtml()
        .Build();

    // Unknown wrappers (span, font, mark…) lose the tag but keep their text; links outside SafeSchemes keep only their text.
    private readonly Converter _toMarkdown = new(new Config
    {
        GithubFlavored = true,
        Tags = { Unknown = Config.UnknownTagsOption.Bypass },
        Formatting = { RemoveComments = true },
        Links = { WhitelistedSchemes = { string.Empty, "http", "https", "mailto" } },
    });

    public string ToHtml(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);

        var document = Markdown.Parse(markdown, _pipeline);
        foreach (var inline in document.Descendants<Inline>())
        {
            switch (inline)
            {
                case LinkInline link when !IsSafe(link.Url):
                    link.Url = BlockedUrl;
                    break;
                case AutolinkInline autolink when !IsSafe(autolink.Url):
                    autolink.Url = BlockedUrl;
                    break;
            }
        }

        using var writer = new StringWriter();
        var renderer = new HtmlRenderer(writer);
        _pipeline.Setup(renderer);
        renderer.Render(document);
        return writer.ToString();
    }

    public string ToMarkdown(string html)
    {
        ArgumentNullException.ThrowIfNull(html);

        // ReverseMarkdown parses with AngleSharp too; cleaning the same DOM first keeps the two in agreement.
        var document = new HtmlParser().ParseDocument(html);
        foreach (var element in document.QuerySelectorAll(DroppedTags).ToList())
        {
            element.Remove();
        }

        return _toMarkdown.Convert(document.Body?.InnerHtml ?? string.Empty).Trim();
    }

    /// <summary>Relative URLs and http, https, mailto. Browsers ignore whitespace and control characters inside a scheme, so those are removed first.</summary>
    private static bool IsSafe(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return true;
        }

        var compact = string.Concat(url.Where(c => c > ' '));
        var colon = compact.IndexOf(':');
        var firstDelimiter = compact.IndexOfAny(['/', '?', '#']);
        var hasScheme = colon > 0 && (firstDelimiter < 0 || colon < firstDelimiter);
        return !hasScheme || SafeSchemes.Contains(compact[..colon], StringComparer.OrdinalIgnoreCase);
    }
}
