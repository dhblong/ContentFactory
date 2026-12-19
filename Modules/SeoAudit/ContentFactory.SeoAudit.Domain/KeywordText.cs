using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ContentFactory.SeoAudit.Domain;

/// <summary>
/// Keyword matching as the rules use it: case-insensitive, diacritics significant ("đèn" ≠ "den"),
/// Unicode NFC, whole phrase on word boundaries.
/// </summary>
public static partial class KeywordText
{
    public static string Normalize(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty : Spaces().Replace(text.Normalize(NormalizationForm.FormC), " ").Trim().ToLowerInvariant();

    public static bool Contains(string? text, string keyword) => IndexOf(text, keyword) >= 0;

    /// <summary>Position of the keyword in the normalized text, or -1.</summary>
    public static int IndexOf(string? text, string keyword)
    {
        var phrase = Normalize(keyword);
        return phrase.Length == 0 ? -1 : Phrase(phrase).Match(Normalize(text)) is { Success: true } m ? m.Index : -1;
    }

    public static int CountOccurrences(string? text, string keyword)
    {
        var phrase = Normalize(keyword);
        return phrase.Length == 0 ? 0 : Phrase(phrase).Count(Normalize(text));
    }

    public static int CountWords(string? text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>"Đèn ngủ gỗ" → "den-ngu-go": the form a keyword takes in a URL.</summary>
    public static string Slug(string? text)
    {
        var builder = new StringBuilder();
        foreach (var c in Normalize(text).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            var plain = c == 'đ' ? 'd' : c;
            builder.Append(char.IsAsciiLetterOrDigit(plain) ? plain : '-');
        }

        return Dashes().Replace(builder.ToString(), "-").Trim('-');
    }

    private static Regex Phrase(string phrase) =>
        new($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(phrase)}(?![\p{{L}}\p{{N}}])", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("-{2,}")]
    private static partial Regex Dashes();
}
