namespace ContentFactory.Markup;

/// <summary>Converts article text between Markdown and HTML. Output HTML is safe to publish: no raw HTML, no script links.</summary>
public interface IMarkupConverter
{
    string ToHtml(string markdown);

    string ToMarkdown(string html);
}
