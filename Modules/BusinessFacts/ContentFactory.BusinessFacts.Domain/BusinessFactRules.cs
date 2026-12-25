using System.Text;
using System.Text.RegularExpressions;

namespace ContentFactory.BusinessFacts.Domain;

public static partial class BusinessFactRules
{
    public const int MaxProfileNameLength = 100;
    public const int MaxInfoLength = 500;
    public const int MaxFactNameLength = 200;
    public const int MaxContentLength = 2_000;
    public const int MaxUsedForLength = 1_000;
    public const int MaxLinkLength = 500;
    public const int MaxDocumentLength = 200_000;

    public static string CleanLine(string? text) => Spaces().Replace((text ?? "").Normalize(NormalizationForm.FormC), " ").Trim();

    public static string CleanText(string? text) =>
        BlankLines().Replace((text ?? "").Normalize(NormalizationForm.FormC).ReplaceLineEndings("\n"), "\n\n").Trim();

    /// <summary>Các cụm "Dùng cho", bỏ trùng và cụm không có chữ hay số nào.</summary>
    public static IReadOnlyList<string> Phrases(string? usedFor) =>
        [.. (usedFor ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(CleanLine).Where(p => Words(p).Length > 0).DistinctBy(Words)];

    /// <summary>Chữ thường, chỉ còn các từ cách nhau một dấu cách; giữ dấu tiếng Việt.</summary>
    public static string Words(string? text) =>
        string.Join(' ', Word().Matches((text ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant()).Select(m => m.Value));

    /// <summary>Cụm từ có nằm trọn từ trong câu không: "bàn" không khớp "bán", "đèn" không khớp "đènled".</summary>
    public static bool ContainsPhrase(string? text, string phrase) =>
        Words(phrase) is { Length: > 0 } words && $" {Words(text)} ".Contains($" {words} ", StringComparison.Ordinal);

    /// <summary>Các con số trong chữ, bỏ dấu ngăn hàng nghìn: "450.000đ" và "450000" là một số.</summary>
    public static IReadOnlyList<string> Numbers(string text) =>
        [.. Number().Matches(text).Select(m => Thousands().IsMatch(m.Value) ? m.Value.Replace(".", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal) : m.Value.Replace(',', '.')).Distinct()];

    /// <summary>Chia tài liệu tại chỗ xuống dòng; dòng dài hơn một phần thì cắt ở dấu cách.</summary>
    public static IReadOnlyList<string> SplitDocument(string text, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = new List<string>();
        var rest = text.Trim();
        while (rest.Length > maxLength)
        {
            var cut = rest.LastIndexOf('\n', maxLength - 1);
            cut = cut < maxLength / 2 ? rest.LastIndexOf(' ', maxLength - 1) : cut;
            cut = cut < maxLength / 2 ? maxLength : cut;
            parts.Add(rest[..cut].TrimEnd());
            rest = rest[cut..].TrimStart();
        }

        if (rest.Length > 0)
        {
            parts.Add(rest);
        }

        return parts;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\n[^\S\n]*(?:\n[^\S\n]*)+")]
    private static partial Regex BlankLines();

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"[0-9]+(?:[.,][0-9]+)*")]
    private static partial Regex Number();

    [GeneratedRegex(@"^[0-9]{1,3}(?:[.,][0-9]{3})+$")]
    private static partial Regex Thousands();
}
