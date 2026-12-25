using System.Text.Json;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Infrastructure.Lsi;

public sealed class LsiGenerator(IEnumerable<IAiJsonClient> clients) : ILsiGenerator
{
    private const int MaxLsi = 30;

    public async Task<IReadOnlyList<string>> GenerateAsync(string keyword, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        var json = await KeywordAi.CallAsync<LsiReply>(clients, model, LsiPrompt.Build(KeywordText.Clean(keyword), model.Kind), LsiPrompt.Schema, ct);

        var mainKey = KeywordText.Key(keyword);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var item in Parse(json))
        {
            var clean = KeywordText.Clean(item);
            var key = KeywordText.Key(clean);
            if (!KeywordText.IsValid(clean) || key.Contains(mainKey, StringComparison.Ordinal) || !seen.Add(key))
            {
                continue;
            }

            result.Add(clean);
            if (result.Count == MaxLsi)
            {
                break;
            }
        }

        return result.Count > 0
            ? result
            : throw new KeywordSourceException($"{model.Name} không trả về danh sách LSI hợp lệ. Hãy thử lại hoặc chọn AI khác.");
    }

    private static List<string> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("lsi", out var lsi)
                && lsi.ValueKind == JsonValueKind.Array
                ? [.. lsi.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!)]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
