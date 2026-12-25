using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Application;

/// <summary>Quy tắc làm sạch và kiểm tra từ khóa cho giao diện, để Shell không phải tham chiếu tầng Domain.</summary>
public static class KeywordInput
{
    public const int MaxLength = KeywordText.MaxLength;

    public const int MaxWords = KeywordText.MaxWords;

    public static string Clean(string text) => KeywordText.Clean(text);

    public static string Key(string text) => KeywordText.Key(text);

    public static IReadOnlyList<string> Lines(string text) => KeywordText.Lines(text);

    public static bool IsValid(string cleaned) => KeywordText.IsValid(cleaned);

    /// <summary>Có ký tự lạ, URL, toán tử tìm kiếm… (cùng quy tắc với bước Xem trước).</summary>
    public static bool IsStrange(string text) => KeywordJunk.IsStrange(KeywordText.Clean(text));
}
