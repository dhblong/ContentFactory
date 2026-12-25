using System.Text.Json;
using System.Text.RegularExpressions;
using ContentFactory.Ai;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Domain;

namespace ContentFactory.WritingStyles.Infrastructure;

public sealed partial class StyleAnalyzer(IEnumerable<IAiJsonClient> clients) : IStyleAnalyzer
{
    public Task<StyleGuide> AnalyzeAsync(IReadOnlyList<string> samples, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(model);
        return AskAsync(StylePrompt.Build(samples, model.Kind), samples, model, ct);
    }

    public Task<StyleGuide> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(brief);
        ArgumentNullException.ThrowIfNull(model);
        return AskAsync(StylePrompt.BuildSuggestion(brief, model.Kind), [], model, ct);
    }

    private async Task<StyleGuide> AskAsync(string prompt, IReadOnlyList<string> samples, AiModelChoice model, CancellationToken ct)
    {
        var json = await AiJson.CallAsync<StyleReply>(clients, model, prompt, StylePrompt.Schema, ct);
        var guide = Read(json, [.. samples.Select(Plain)]);
        return guide is null || guide == StyleGuide.Empty
            ? throw new AiException($"{model.Name} không trả về văn phong hợp lệ. Hãy thử lại hoặc chọn AI khác.")
            : guide;
    }

    private static StyleGuide? Read(string json, IReadOnlyList<string> samples)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            // Câu không có thật trong bài mẫu là câu AI tự viết: dùng làm ví dụ sẽ dạy sai giọng.
            var examples = Lines(root, "examples").Where(e => Plain(e) is { Length: > 0 } plain && samples.Any(s => s.Contains(plain, StringComparison.Ordinal)));
            return new StyleGuide(
                Text(root, "address"),
                Text(root, "tone"),
                Text(root, "sentences"),
                Text(root, "opening"),
                Text(root, "closing"),
                Text(root, "headings"),
                Text(root, "preferredWords"),
                Text(root, "avoidWords"),
                Join(examples));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(JsonElement root, string name) => Join(Lines(root, name));

    private static string Join(IEnumerable<string> lines)
    {
        var text = string.Join('\n', lines);
        return text.Length > WritingStyleRules.MaxFieldLength ? text[..WritingStyleRules.MaxFieldLength].TrimEnd() : text;
    }

    /// <summary>Model không theo schema có thể trả chuỗi thay cho mảng hoặc ngược lại; nhận cả hai.</summary>
    private static List<string> Lines(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            return [];
        }

        var texts = value.ValueKind switch
        {
            JsonValueKind.String => [value.GetString()!],
            JsonValueKind.Array => value.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!),
            _ => Enumerable.Empty<string>(),
        };
        return [.. texts.Select(WritingStyleRules.CleanText).Where(t => t.Length > 0)];
    }

    /// <summary>Bỏ dấu Markdown, dấu nháy và khoảng trắng thừa để so câu trích với bài gốc.</summary>
    private static string Plain(string text) => WritingStyleRules.CleanLine(Marks().Replace(text, "")).ToLowerInvariant();

    [GeneratedRegex(@"[*_`#>""“”‘’'\\]")]
    private static partial Regex Marks();
}
