using System.Text;
using System.Text.RegularExpressions;

namespace ContentFactory.WritingStyles.Domain;

public static partial class WritingStyleRules
{
    public const int MaxNameLength = 100;
    public const int MaxTitleLength = 300;
    public const int MaxContentLength = 200_000;
    public const int MaxFieldLength = 4_000;
    public const int MaxBriefLength = 2_000;

    /// <summary>Ít hơn số bài này thì kết quả phân tích dễ lệch.</summary>
    public const int RecommendedSamples = 3;

    public static string CleanLine(string? text) => Spaces().Replace((text ?? "").Normalize(NormalizationForm.FormC), " ").Trim();

    public static string CleanText(string? text) =>
        BlankLines().Replace((text ?? "").Normalize(NormalizationForm.FormC).ReplaceLineEndings("\n"), "\n\n").Trim();

    public static int CountWords(string text) => Words().Count(text);

    /// <summary>Bài quá dài thì giữ phần đầu và phần cuối: mở bài và kết bài nói nhiều nhất về văn phong.</summary>
    public static string Excerpt(string content, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length <= maxLength)
        {
            return content;
        }

        var head = maxLength * 2 / 3;
        return $"{content[..head].TrimEnd()}\n[…]\n{content[^(maxLength - head)..].TrimStart()}";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n[^\S\n]*(?:\n[^\S\n]*)+")]
    private static partial Regex BlankLines();

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Words();
}
