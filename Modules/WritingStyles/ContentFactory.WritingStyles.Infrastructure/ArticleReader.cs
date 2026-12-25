using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Markup;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Domain;

namespace ContentFactory.WritingStyles.Infrastructure;

public sealed class ArticleReader(IMarkupConverter markup) : IArticleReader
{
    private const long MaxFileBytes = 20 * 1024 * 1024;

    /// <summary>Trang có ít chữ hơn mức này thường là trang dựng bằng JavaScript hoặc trang chặn truy cập.</summary>
    private const int MinPageWords = 50;

    private const int MinArticleWords = 80;

    private const string Noise =
        "script, style, noscript, template, iframe, object, embed, svg, form, button, nav, aside, footer, header, img, picture, video, audio, " +
        "#comments, .comments, .comment-respond, .related, .related-posts, .breadcrumb, .breadcrumbs, .toc, #toc, #ez-toc-container, .sharedaddy";

    // Từ chắc chắn nhất đến ít chắc chắn nhất.
    private static readonly string[] ArticleSelectors =
        ["[itemprop=articleBody]", ".entry-content, .post-content, .article-content, .article-body", "article", "main"];

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    public async Task<Result<SampleInput>> ReadFileAsync(string path, CancellationToken ct)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".txt" or ".md" or ".html" or ".htm" or ".docx"))
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.FileUnsupported);
        }

        var fileName = Path.GetFileName(path);
        var name = Path.GetFileNameWithoutExtension(path);
        try
        {
            if (new FileInfo(path).Length > MaxFileBytes)
            {
                return Result.Failure<SampleInput>(WritingStyleErrors.FileTooLarge);
            }

            var bytes = await File.ReadAllBytesAsync(path, ct);
            if (extension == ".docx")
            {
                return NotEmpty(name, ReadWord(bytes), fileName);
            }

            var text = StrictUtf8.GetString(bytes).TrimStart('\uFEFF');
            if (extension is ".html" or ".htm")
            {
                var (title, content) = Extract(text);
                return NotEmpty(title.Length > 0 ? title : name, content, fileName);
            }

            var heading = extension == ".md" ? text.Split('\n').FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim() : null;
            return NotEmpty(string.IsNullOrEmpty(heading) ? name : heading, text, fileName);
        }
        catch (DecoderFallbackException)
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.FileNotUtf8);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.FileCorrupt);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result.Failure<SampleInput>(WritingStyleErrors.FileUnreadable(ex.Message));
        }
    }

    public Result<SampleInput> ReadPage(ArticlePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var (title, content) = Extract(page.Html);
        return WritingStyleRules.CountWords(content) < MinPageWords
            ? Result.Failure<SampleInput>(WritingStyleErrors.ArticleNotFound)
            : Result.Success(new SampleInput(title, content, page.Url.AbsoluteUri));
    }

    private static Result<SampleInput> NotEmpty(string title, string content, string source)
    {
        var clean = WritingStyleRules.CleanText(content);
        return clean.Length == 0
            ? Result.Failure<SampleInput>(WritingStyleErrors.ContentRequired)
            : Result.Success(new SampleInput(title, clean, source));
    }

    private (string Title, string Content) Extract(string html)
    {
        var document = new HtmlParser().ParseDocument(html);
        var title = WritingStyleRules.CleanLine(
            document.QuerySelector("meta[property='og:title']")?.GetAttribute("content")
            ?? document.QuerySelector("h1")?.TextContent
            ?? document.Title);
        foreach (var element in document.QuerySelectorAll(Noise).ToList())
        {
            element.Remove();
        }

        var article = FindArticle(document);
        if (article is null)
        {
            return (title, "");
        }

        // Link không nói gì về văn phong; giữ lại chữ.
        foreach (var link in article.QuerySelectorAll("a").ToList())
        {
            link.Replace([.. link.ChildNodes]);
        }

        return (title, WritingStyleRules.CleanText(markup.ToMarkdown(article.InnerHtml)));
    }

    private static IElement? FindArticle(IDocument document)
    {
        foreach (var selector in ArticleSelectors)
        {
            var best = document.QuerySelectorAll(selector).MaxBy(e => e.TextContent.Length);
            if (best is not null && WritingStyleRules.CountWords(best.TextContent) >= MinArticleWords)
            {
                return best;
            }
        }

        // Trang không đánh dấu bài viết: lấy khối chứa trực tiếp nhiều chữ trong đoạn văn nhất.
        var block = document.QuerySelectorAll("p")
            .Where(p => p.ParentElement is not null)
            .GroupBy(p => p.ParentElement!)
            .MaxBy(g => g.Sum(p => p.TextContent.Length))?.Key;
        return block is not null && WritingStyleRules.CountWords(block.TextContent) >= MinArticleWords ? block : document.Body;
    }

    private static string ReadWord(byte[] bytes)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var document = LoadXml(archive, "word/document.xml") ?? throw new InvalidDataException("word/document.xml");

        // Mã style đổi theo ngôn ngữ của Word ("Heading1", "u1"…), còn tên bên trong luôn là "heading 1".
        var headings = (LoadXml(archive, "word/styles.xml")?.Descendants(W + "style") ?? [])
            .Select(s => (Id: (string?)s.Attribute(W + "styleId"), Name: (string?)s.Element(W + "name")?.Attribute(W + "val")))
            .Where(s => s.Id is not null && HeadingLevel(s.Name) > 0)
            .DistinctBy(s => s.Id)
            .ToDictionary(s => s.Id!, s => HeadingLevel(s.Name));

        // Hộp chữ được ghi hai lần; bản Fallback dành cho Word cũ.
        document.Descendants(Mc + "Fallback").Remove();

        var text = new StringBuilder();
        foreach (var paragraph in document.Descendants(W + "p"))
        {
            var line = new StringBuilder();
            foreach (var node in paragraph.Descendants().Where(n => n.Ancestors(W + "p").First() == paragraph))
            {
                if (node.Name == W + "t")
                {
                    line.Append(node.Value);
                }
                else if (node.Name == W + "tab" && node.Parent?.Name == W + "r")
                {
                    line.Append(' ');
                }
                else if (node.Name == W + "br" || node.Name == W + "cr")
                {
                    line.Append('\n');
                }
            }

            if (string.IsNullOrWhiteSpace(line.ToString()))
            {
                continue;
            }

            var properties = paragraph.Element(W + "pPr");
            var style = (string?)properties?.Element(W + "pStyle")?.Attribute(W + "val");
            var prefix = style is not null && headings.TryGetValue(style, out var level) ? new string('#', level) + " "
                : properties?.Element(W + "numPr") is not null ? "- "
                : "";
            text.Append(prefix).Append(line.ToString().Trim()).Append("\n\n");
        }

        return text.ToString();
    }

    private static int HeadingLevel(string? name) =>
        string.Equals(name, "Title", StringComparison.OrdinalIgnoreCase) ? 1
        : name is not null && name.StartsWith("heading ", StringComparison.OrdinalIgnoreCase) && int.TryParse(name.AsSpan(8), out var level) && level is >= 1 and <= 6 ? level
        : 0;

    private static XDocument? LoadXml(ZipArchive archive, string name)
    {
        if (archive.GetEntry(name) is not { } entry)
        {
            return null;
        }

        if (entry.Length > 5 * MaxFileBytes)
        {
            throw new InvalidDataException(name);
        }

        using var stream = entry.Open();
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 5 * MaxFileBytes });
        return XDocument.Load(xml);
    }
}
