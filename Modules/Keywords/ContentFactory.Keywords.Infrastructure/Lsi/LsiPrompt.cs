using ContentFactory.Ai;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Keywords.Infrastructure.Lsi;

public static class LsiPrompt
{
    public const string Schema =
        """{"type":"object","properties":{"lsi":{"type":"array","items":{"type":"string"},"minItems":15,"maxItems":30}},"required":["lsi"]}""";

    public static string Build(string keyword, AiKind kind)
    {
        var prompt = $"""
            Bạn là chuyên gia SEO tiếng Việt. Hãy liệt kê 15–30 cụm từ khóa LSI cho từ khóa chính "{keyword}".
            Cụm LSI là các cụm liên quan về nghĩa và các thực thể thường xuất hiện cùng chủ đề: chất liệu, công dụng, đối tượng sử dụng, ngữ cảnh sử dụng.
            Yêu cầu:
            - Viết tiếng Việt có dấu, mỗi cụm 1–6 từ.
            - Không lặp lại từ khóa chính và không viết biến thể của nó.
            - Không dùng các biến thể mua bán như "mua", "giá rẻ", "giá bao nhiêu", "ở đâu".
            """;
        return AiJson.NeedsJsonHint(kind)
            ? prompt + "\nTrả lời bằng JSON có khóa \"lsi\" là mảng chuỗi."
            : prompt;
    }
}
