namespace ContentFactory.PromptEngine.Application;

/// <param name="Snippet">Đoạn để chèn vào mẫu; biến có thể trống được bọc điều kiện.</param>
public sealed record PromptVariable(string Name, string Label, string Snippet);

internal static class PromptVariables
{
    public const string Topic = "topic";
    public const string ContentType = "content_type";
    public const string Language = "language";
    public const string Goal = "goal";
    public const string Tone = "tone";
    public const string Style = "style";
    public const string Reader = "reader";
    public const string Intent = "intent";
    public const string Approach = "approach";
    public const string MainKeyword = "main_keyword";
    public const string SecondaryKeywords = "secondary_keywords";
    public const string Lsi = "lsi";
    public const string WordCount = "word_count";
    public const string Notes = "notes";
    public const string Facts = "facts";
    public const string Variation = "variation";

    public static readonly IReadOnlyList<PromptVariable> All =
    [
        Always(Topic, "Tiêu đề bài"),
        Always(ContentType, "Loại bài"),
        Always(Language, "Ngôn ngữ"),
        Optional(MainKeyword, "Từ khóa chính"),
        Optional(SecondaryKeywords, "Từ khóa phụ", isBlock: true),
        Optional(Lsi, "Từ liên quan (LSI)", isBlock: true),
        Optional(Reader, "Người đọc"),
        Optional(Intent, "Nhu cầu người đọc"),
        Optional(Approach, "Cách viết theo nhu cầu", bare: true),
        Optional(WordCount, "Số từ"),
        Optional(Goal, "Mục tiêu chiến dịch"),
        Optional(Tone, "Giọng văn của chiến dịch"),
        Optional(Style, "Quy tắc văn phong", isBlock: true),
        Optional(Notes, "Yêu cầu riêng của bài", isBlock: true),
        Optional(Facts, "Thông tin thật", isBlock: true),
        Optional(Variation, "Hướng biến thể", isBlock: true),
    ];

    private static PromptVariable Always(string name, string label) => new(name, label, $"{{{{{name}}}}}");

    private static PromptVariable Optional(string name, string label, bool isBlock = false, bool bare = false) =>
        new(name, label, $"{{{{#if:{name}}}}}\n{(bare ? "" : label + (isBlock ? ":\n" : ": "))}{{{{{name}}}}}{{{{/if:{name}}}}}");
}
