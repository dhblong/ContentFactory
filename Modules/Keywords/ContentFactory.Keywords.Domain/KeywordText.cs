using System.Text;

namespace ContentFactory.Keywords.Domain;

public static class KeywordText
{
    public const int MaxLength = 80;
    public const int MaxWords = 10;

    public static string Clean(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        // Ký tự vô hình hay dính theo khi dán từ web; giữ lại thì hai từ trông giống hệt nhau vẫn bị coi là khác nhau.
        var visible = string.Concat(raw.Where(c => c is not ('\u200B' or '\u200C' or '\u200D' or '\u2060' or '\uFEFF')));
        var normalized = visible.Normalize(NormalizationForm.FormC);
        return string.Join(' ', normalized.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Mỗi dòng một từ khóa; dòng dán từ Excel/Sheets (cách nhau bằng tab) chỉ lấy ô đầu. Bỏ dòng trống.</summary>
    public static IReadOnlyList<string> Lines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return
        [
            .. text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.IndexOf('\t', StringComparison.Ordinal) is var tab and >= 0 ? line[..tab] : line)
                .Where(cell => !string.IsNullOrWhiteSpace(cell)),
        ];
    }

    public static string Key(string raw) => Clean(raw).ToLowerInvariant();

    public static bool IsValid(string cleaned)
    {
        ArgumentNullException.ThrowIfNull(cleaned);
        if (cleaned.Length is 0 or > MaxLength)
        {
            return false;
        }

        return cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= MaxWords;
    }
}
