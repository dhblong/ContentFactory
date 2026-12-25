using System.Text.Json;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Keywords.Infrastructure.Lsi;

/// <summary>Nhờ AI xếp từ khóa vào nhóm giữ, từ rác hoặc lạc chủ đề. AI trả số thứ tự nên không lệch chính tả.</summary>
public sealed class KeywordJudge(IEnumerable<IAiJsonClient> clients) : IKeywordJudge
{
    public async Task<IReadOnlyList<KeywordVerdict>> JudgeAsync(IReadOnlyList<string> keywords, string topic, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(model);
        var json = await KeywordAi.CallAsync<KeywordJudgeReply>(
            clients, model, KeywordJudgePrompt.Build(keywords, topic, model.Kind), KeywordJudgePrompt.Schema, ct);
        return Parse(json, keywords.Count, hasTopic: !string.IsNullOrWhiteSpace(topic))
            ?? throw new KeywordSourceException($"{model.Name} không trả về kết quả lọc hợp lệ.");
    }

    private static KeywordVerdict[]? Parse(string json, int count, bool hasTopic)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var groups = new List<(KeywordVerdict Verdict, HashSet<int> Numbers)>();
            foreach (var (name, verdict) in new[]
            {
                ("keep", KeywordVerdict.Keep),
                ("junk", KeywordVerdict.Junk),
                ("offTopic", hasTopic ? KeywordVerdict.OffTopic : KeywordVerdict.Keep),
            })
            {
                if (root.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
                {
                    groups.Add((verdict, AiJson.Numbers(array)));
                }
            }

            if (groups.Count == 0)
            {
                return null;
            }

            var result = new KeywordVerdict[count];
            for (var i = 0; i < count; i++)
            {
                // Thiếu, hoặc AI tự mâu thuẫn: coi như chưa kiểm tra để không loại nhầm.
                var found = groups.Where(g => g.Numbers.Contains(i + 1)).Select(g => g.Verdict).Distinct().ToList();
                result[i] = found.Count == 1 ? found[0] : KeywordVerdict.Unchecked;
            }

            return result;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
