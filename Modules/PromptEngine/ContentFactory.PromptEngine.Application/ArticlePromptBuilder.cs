using ContentFactory.BuildingBlocks.Results;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public enum ArticlePromptKind
{
    Social,
    Seo,
    LongForm,
}

public enum ArticlePromptIntent
{
    Learn,
    Ideas,
    Compare,
    Buy,
}

/// <summary>Phần chung của mọi bài. <see cref="StyleRules"/>: tên mục và nội dung quy tắc văn phong, mục trống được bỏ qua.</summary>
public sealed record ArticlePromptSettings(
    ArticlePromptKind Kind,
    string Language,
    string? Goal,
    string? Tone,
    IReadOnlyList<KeyValuePair<string, string>> StyleRules,
    int Variants,
    string Seed);

/// <summary>Chủ đề nhập tay chỉ có <see cref="Title"/>. <see cref="Facts"/>: khối thông tin thật đã ghép sẵn; trống thì prompt không có khối này.</summary>
public sealed record ArticlePromptInput(
    string Title,
    string? MainKeyword = null,
    IReadOnlyList<string>? SecondaryKeywords = null,
    ArticlePromptIntent? Intent = null,
    string? Reader = null,
    int? WordCount = null,
    string? Notes = null,
    string? Facts = null)
{
    /// <summary>Từ liên quan tới từ khóa chính; trống thì prompt không có mục này.</summary>
    public IReadOnlyList<string> Lsi { get; init; } = [];
}

/// <summary><see cref="Article"/> và <see cref="Variant"/> đếm từ 0.</summary>
public sealed record ArticlePrompt(int Article, int Variant, string System, string User)
{
    /// <summary>Bản đầy đủ để dán vào ô chat.</summary>
    public string FullText => $"{System}\n\n{User}";
}

public interface IArticlePromptBuilder
{
    /// <summary>Ghép prompt từ thư viện khối; không gọi AI, không lưu gì.</summary>
    /// <param name="draft">Bản mẫu chưa lưu, để xem trước.</param>
    Task<Result<IReadOnlyList<ArticlePrompt>>> BuildAsync(
        ArticlePromptSettings settings, IReadOnlyList<ArticlePromptInput> articles, CancellationToken ct, PromptDraft? draft = null);
}

public sealed class ArticlePromptBuilder(PromptEngineService engine) : IArticlePromptBuilder
{
    public async Task<Result<IReadOnlyList<ArticlePrompt>>> BuildAsync(
        ArticlePromptSettings settings, IReadOnlyList<ArticlePromptInput> articles, CancellationToken ct, PromptDraft? draft = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(articles);
        var kind = Enum.Parse<PromptContentType>(settings.Kind.ToString());
        var style = string.Join('\n', settings.StyleRules.Where(r => !string.IsNullOrWhiteSpace(r.Value)).Select(r => $"- {r.Key}: {Indent(r.Value)}"));
        var contexts = articles.Select(a => new PromptContext(a.Title, kind, LanguageName(settings.Language), settings.Goal, settings.Tone, Variables(a, style))).ToList();
        var compiled = await engine.CompileManyAsync(kind, contexts, settings.Variants, settings.Seed, ct, draft);
        return compiled.IsSuccess
            ? Result.Success<IReadOnlyList<ArticlePrompt>>([.. compiled.Value.SelectMany((prompts, article) => prompts.Select((p, variant) => new ArticlePrompt(article, variant, p.System, p.User)))])
            : Result.Failure<IReadOnlyList<ArticlePrompt>>(compiled.Error);
    }

    private static Dictionary<string, string> Variables(ArticlePromptInput article, string style) => new()
    {
        [PromptVariables.Style] = style,
        [PromptVariables.Reader] = article.Reader ?? "",
        [PromptVariables.Intent] = article.Intent switch
        {
            ArticlePromptIntent.Learn => "tìm hiểu, muốn biết cách làm",
            ArticlePromptIntent.Ideas => "tìm mẫu và ý tưởng",
            ArticlePromptIntent.Compare => "so sánh để chọn mua",
            ArticlePromptIntent.Buy => "muốn mua ngay",
            _ => "",
        },
        [PromptVariables.Approach] = article.Intent switch
        {
            ArticlePromptIntent.Learn => "Viết bài hướng dẫn: trả lời thẳng câu hỏi chính ngay đầu bài, sau đó giải thích từng bước hoặc từng ý, nêu lỗi thường gặp.",
            ArticlePromptIntent.Ideas => "Viết bài gợi ý mẫu và ý tưởng: chia theo phong cách, không gian hoặc nhu cầu; mỗi ý nói rõ hợp với ai và cách áp dụng.",
            ArticlePromptIntent.Compare => "Viết bài giúp chọn mua: nêu tiêu chí chọn, so sánh các loại (dùng bảng khi hợp), gợi ý theo từng nhu cầu, nói cả nhược điểm.",
            ArticlePromptIntent.Buy => "Viết bài cho người sắp mua: nêu lợi ích chính, giải đáp băn khoăn trước khi mua, kết bằng lời mời hành động rõ ràng.",
            _ => "",
        },
        [PromptVariables.MainKeyword] = article.MainKeyword ?? "",
        [PromptVariables.SecondaryKeywords] = string.Join('\n', (article.SecondaryKeywords ?? []).Select(k => $"- {k}")),
        [PromptVariables.Lsi] = string.Join('\n', article.Lsi.Select(k => $"- {k}")),
        [PromptVariables.WordCount] = article.WordCount?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
        [PromptVariables.Notes] = article.Notes ?? "",
        [PromptVariables.Facts] = article.Facts ?? "",
    };

    private static string Indent(string text) => text.Trim().Contains('\n', StringComparison.Ordinal)
        ? "\n" + string.Join('\n', text.Trim().Split('\n').Select(l => $"  - {l.Trim()}"))
        : text.Trim();

    private static string LanguageName(string code) => code.Split('-')[0].ToLowerInvariant() switch
    {
        "vi" => "tiếng Việt",
        "en" => "tiếng Anh",
        "ja" => "tiếng Nhật",
        "ko" => "tiếng Hàn",
        "zh" => "tiếng Trung",
        "th" => "tiếng Thái",
        _ => $"ngôn ngữ có mã {code}",
    };
}
