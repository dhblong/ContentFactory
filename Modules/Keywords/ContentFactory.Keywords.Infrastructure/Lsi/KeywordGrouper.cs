using System.Text.Json;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Keywords.Infrastructure.Lsi;

/// <summary>Nhờ AI đề xuất nhóm chủ đề, rồi xếp từ khóa vào các nhóm đã chốt theo số thứ tự.</summary>
public sealed class KeywordGrouper(IEnumerable<IAiJsonClient> clients) : IKeywordGrouper
{
    public async Task<IReadOnlyList<string>> ProposeAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> knownGroups, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        var json = await KeywordAi.CallAsync<GroupNamesReply>(
            clients, model, KeywordGrouperPrompt.BuildPropose(keywords, knownGroups, model.Kind), KeywordGrouperPrompt.NamesSchema, ct);
        return ReadArray(json, "groups", array => array.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()!)
                .ToList())
            ?? throw new KeywordSourceException($"{model.Name} không trả về danh sách nhóm hợp lệ.");
    }

    public async Task<IReadOnlyList<int?>> AssignAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(model);
        var json = await KeywordAi.CallAsync<GroupAssignmentsReply>(
            clients, model, KeywordGrouperPrompt.BuildAssign(keywords, groups, model.Kind), KeywordGrouperPrompt.AssignmentsSchema, ct);
        return ReadArray(json, "assignments", array => Assignments(array, keywords.Count, groups.Count))
            ?? throw new KeywordSourceException($"{model.Name} không trả về kết quả xếp nhóm hợp lệ.");
    }

    private static int?[] Assignments(JsonElement array, int keywordCount, int groupCount)
    {
        var candidates = new HashSet<int>[keywordCount];
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("group", out var groupElement)
                || AiJson.Number(groupElement) is not { } group || group < 1 || group > groupCount
                || !item.TryGetProperty("keywords", out var keywords) || keywords.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var number in AiJson.Numbers(keywords).Where(n => n >= 1 && n <= keywordCount))
            {
                (candidates[number - 1] ??= []).Add(group - 1);
            }
        }

        // AI xếp một từ vào hai nhóm: để người dùng quyết, không chọn bừa.
        return [.. candidates.Select(c => c is { Count: 1 } ? c.Single() : (int?)null)];
    }

    private static T? ReadArray<T>(string json, string name, Func<JsonElement, T> read)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(name, out var array)
                && array.ValueKind == JsonValueKind.Array
                ? read(array)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
