using System.Text.RegularExpressions;

namespace ContentFactory.Keywords.Domain;

/// <summary>Nhận ra từ khóa kỳ lạ: ký tự lạ, chữ không phải Latin, URL, toán tử tìm kiếm, chuỗi không có chữ cái.</summary>
public static partial class KeywordJunk
{
    /// <param name="cleaned">Từ đã qua <see cref="KeywordText.Clean"/> (chuẩn NFC), để dấu tiếng Việt không bị coi là ký tự lạ.</param>
    public static bool IsStrange(string cleaned)
    {
        ArgumentNullException.ThrowIfNull(cleaned);
        return !Letter().IsMatch(cleaned)
            || StrangeCharacter().IsMatch(cleaned)
            || Hashtag().IsMatch(cleaned)
            || SearchOperator().IsMatch(cleaned)
            || Url().IsMatch(cleaned)
            || RepeatedMark().IsMatch(cleaned);
    }

    [GeneratedRegex(@"\p{L}")]
    private static partial Regex Letter();

    // Cho phép chữ Latin (kể cả tiếng Việt), số và các dấu hay gặp trong kích thước, đơn vị, câu hỏi.
    [GeneratedRegex(@"[^A-Za-z\u00C0-\u00D6\u00D8-\u00F6\u00F8-\u024F\u1E00-\u1EFF0-9 .,\-–/&+'’%()""“”?!:#°º²³½¼¾×*~″′—‘]")]
    private static partial Regex StrangeCharacter();

    // Dấu # chỉ hợp lệ trong tên ngôn ngữ c#, f#.
    [GeneratedRegex(@"(?<!\b[cf])#|#(?=[\p{L}0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hashtag();

    [GeneratedRegex(@"\b(site|inurl|intitle|intext|inanchor|filetype|cache|related|allin[a-z]+):", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SearchOperator();

    // asp.net, ado.net, vb.net là tên công nghệ, không phải tên miền.
    [GeneratedRegex(@"https?:|www\.|[a-z0-9-](?<!\b(asp|ado|vb))\.net\b|[a-z0-9-]\.(com|vn|org|info|shop|store|io|xyz|edu|gov)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Url();

    [GeneratedRegex(@"([^\p{L}0-9 ])\1{2,}")]
    private static partial Regex RepeatedMark();
}
