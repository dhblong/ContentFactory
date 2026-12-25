using System.Text.RegularExpressions;

namespace ContentFactory.ContentGeneration.Domain;

/// <summary>Bài AI trả về, đã tách tiêu đề, meta description và nội dung Markdown.</summary>
public sealed partial record ArticleText(string? Title, string? Meta, string Body)
{
    private const string ThinkEnd = "</think>";

    /// <summary>Số dòng đầu bài được coi là chỗ có thể đặt tiêu đề và meta.</summary>
    private const int HeadLines = 12;

    /// <param name="plain">Bài mạng xã hội: giữ nguyên nội dung, không tìm tiêu đề và meta.</param>
    public static ArticleText Parse(string reply, bool plain)
    {
        ArgumentNullException.ThrowIfNull(reply);
        var text = reply.ReplaceLineEndings("\n").Trim();
        if (text.StartsWith("<think>", StringComparison.Ordinal))
        {
            var end = text.LastIndexOf(ThinkEnd, StringComparison.Ordinal);
            text = end < 0 ? "" : text[(end + ThinkEnd.Length)..].Trim();
        }

        if (Fence().Match(text) is { Success: true } fence)
        {
            text = fence.Groups[1].Value.Trim();
        }

        if (plain)
        {
            return new ArticleText(null, null, text);
        }

        var lines = text.Split('\n').ToList();
        string? title = null, meta = null;
        var titleLine = lines.FindIndex(l => TitleLine().IsMatch(l));
        if (titleLine is >= 0 and < HeadLines)
        {
            title = Clean(TitleLine().Match(lines[titleLine]).Groups[1].Value);
            // Bỏ cả lời dẫn đứng trước tiêu đề, nhưng meta có thể nằm ở đó.
            var before = lines[..titleLine];
            lines.RemoveRange(0, titleLine + 1);
            lines.InsertRange(0, before.Where(l => MetaLine().IsMatch(l)));
        }

        var metaLine = lines.FindIndex(l => MetaLine().IsMatch(l));
        if (metaLine is >= 0 and < HeadLines)
        {
            meta = Clean(MetaLine().Match(lines[metaLine]).Groups[1].Value);
            lines.RemoveAt(metaLine);
        }

        return new ArticleText(Empty(title), Empty(meta), string.Join('\n', lines).Trim());
    }

    /// <summary>Bản Markdown đầy đủ để chép hoặc xuất.</summary>
    public string ToMarkdown() => string.Join(
        "\n\n",
        new[] { Title is null ? null : $"# {Title}", Meta is null ? null : $"Meta description: {Meta}", Body }.Where(p => !string.IsNullOrEmpty(p)));

    public int WordCount => CountWords(Body);

    public static int CountWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit));
    }

    private static string Clean(string text) => text.Trim().Trim('*', '_', '"', '“', '”', '[', ']').Trim();

    private static string? Empty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    [GeneratedRegex(@"^```(?:markdown|md)?[ \t]*\n(.*)\n```$", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Fence();

    [GeneratedRegex(@"^\s*#\s+(.+?)\s*#*\s*$")]
    private static partial Regex TitleLine();

    [GeneratedRegex(@"^[\s>*_#-]*meta(?:[ -]?description)?[\s*_]*:[\s*_]*(.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex MetaLine();
}
