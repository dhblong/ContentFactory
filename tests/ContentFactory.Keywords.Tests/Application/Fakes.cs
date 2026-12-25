using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Tests.Application;

internal sealed class FakeKeywordRepository : IKeywordRepository
{
    private long _nextId = 1;
    private long _nextLsiId = 1;
    private int _nextGroupId = 1;

    public List<(long Id, string Text, KeywordMetrics Metrics, KeywordSource Source, DateTime? Updated, HashSet<int> Groups)> Keywords { get; } = [];

    public List<(long Id, long KeywordId, string Text, long? Avg, LsiSource Source)> Lsi { get; } = [];

    public Dictionary<int, string> Groups { get; } = [];

    public Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<KeywordDto>>([.. Keywords.Select(k => new KeywordDto(
            k.Id, k.Text, k.Metrics, k.Source, k.Updated, Lsi.Count(l => l.KeywordId == k.Id), [.. k.Groups.Order()]))]);

    public Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<string>>(Keywords.Select(k => KeywordText.Key(k.Text)).Where(keys.Contains).ToHashSet());

    public Task<IReadOnlyList<long>> AddAsync(IReadOnlyList<NewKeyword> keywords, string? groupName, DateTime now, CancellationToken ct)
    {
        var ids = new List<long>();
        foreach (var keyword in keywords)
        {
            if (Keywords.Any(k => KeywordText.Key(k.Text) == KeywordText.Key(keyword.Text)))
            {
                continue;
            }

            Keywords.Add((_nextId, KeywordText.Clean(keyword.Text), keyword.Metrics, keyword.Source, null, []));
            ids.Add(_nextId++);
        }

        // Như kho thật: nhóm chỉ được tạo (cùng giao dịch) khi có từ khóa mới.
        if (groupName is not null && ids.Count > 0)
        {
            var group = GetOrCreateGroupAsync(groupName, ct).Result;
            Keywords.Where(k => ids.Contains(k.Id)).ToList().ForEach(k => k.Groups.Add(group));
        }

        return Task.FromResult<IReadOnlyList<long>>(ids);
    }

    public Task UpdateMetricsAsync(IReadOnlyList<(long Id, KeywordMetrics Metrics)> rows, DateTime now, CancellationToken ct)
    {
        foreach (var (id, metrics) in rows)
        {
            var index = Keywords.FindIndex(k => k.Id == id);
            Keywords[index] = Keywords[index] with { Metrics = metrics, Updated = now };
        }

        return Task.CompletedTask;
    }

    public Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct)
    {
        var removed = Lsi.RemoveAll(l => ids.Contains(l.KeywordId));
        Keywords.RemoveAll(k => ids.Contains(k.Id));
        return Task.FromResult(removed);
    }

    public Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<KeywordGroupDto>>([.. Groups.Select(g => new KeywordGroupDto(g.Key, g.Value))]);

    public Task<int> GetOrCreateGroupAsync(string name, CancellationToken ct)
    {
        var existing = Groups.FirstOrDefault(g => g.Value == name);
        if (existing.Value is not null)
        {
            return Task.FromResult(existing.Key);
        }

        Groups[_nextGroupId] = name;
        return Task.FromResult(_nextGroupId++);
    }

    public Task RenameGroupAsync(int id, string name, CancellationToken ct)
    {
        Groups[id] = name;
        return Task.CompletedTask;
    }

    public Task DeleteGroupAsync(int id, CancellationToken ct)
    {
        Groups.Remove(id);
        Keywords.ForEach(k => k.Groups.Remove(id));
        return Task.CompletedTask;
    }

    public Task AssignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        Keywords.Where(k => ids.Contains(k.Id)).ToList().ForEach(k => k.Groups.Add(groupId));
        return Task.CompletedTask;
    }

    public Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        Keywords.Where(k => ids.Contains(k.Id)).ToList().ForEach(k => k.Groups.Remove(groupId));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LsiDto>>([.. Lsi.Where(l => l.KeywordId == keywordId).Select(l => new LsiDto(l.Id, l.Text, l.Avg, l.Source))]);

    public Task AddLsiAsync(long keywordId, IReadOnlyList<NewLsi> items, DateTime now, CancellationToken ct)
    {
        foreach (var item in items)
        {
            if (!Lsi.Any(l => l.KeywordId == keywordId && KeywordText.Key(l.Text) == KeywordText.Key(item.Text)))
            {
                Lsi.Add((_nextLsiId++, keywordId, item.Text, item.AvgMonthlySearches, item.Source));
            }
        }

        return Task.CompletedTask;
    }

    public Task DeleteLsiAsync(long lsiId, CancellationToken ct)
    {
        Lsi.RemoveAll(l => l.Id == lsiId);
        return Task.CompletedTask;
    }

    public Task UpdateLsiMetricsAsync(IReadOnlyList<(long LsiId, long? AvgMonthlySearches)> rows, CancellationToken ct)
    {
        foreach (var (id, avg) in rows)
        {
            var index = Lsi.FindIndex(l => l.Id == id);
            Lsi[index] = Lsi[index] with { Avg = avg };
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<(long LsiId, long KeywordId, string Text)>> ListLsiForAsync(IReadOnlyList<long> keywordIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<(long, long, string)>>([.. Lsi.Where(l => keywordIds.Contains(l.KeywordId)).Select(l => (l.Id, l.KeywordId, l.Text))]);

    public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LsiByKeywordKeyAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(Lsi
            .GroupBy(l => KeywordText.Key(Keywords.Single(k => k.Id == l.KeywordId).Text))
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(l => l.Text)]));
}

internal sealed class FakeMetricsSource : IKeywordMetricsSource
{
    public List<IReadOnlyList<string>> Calls { get; } = [];

    public Func<string, KeywordMetrics?> Metrics { get; set; } = _ => new KeywordMetrics(100, Competition.Low, 10, null, null);

    public Exception? Failure { get; set; }

    public Action? OnCall { get; set; }

    /// <summary>Như Google: khi cả hai cùng nằm trong một lệnh, khóa (key) bị gộp vào từ đại diện (value).</summary>
    public Dictionary<string, string> CloseVariants { get; } = [];

    /// <summary>Lệnh thứ mấy (đếm từ 1) bắt đầu ném <see cref="Failure"/>; null là mọi lệnh.</summary>
    public int? FailFromCall { get; set; }

    public KeywordIdeaPage Ideas { get; set; } = new([], null);

    public Task<KeywordMetricsLookup> GetMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct)
    {
        Calls.Add(keywords);
        OnCall?.Invoke();
        if (Failure is not null && Calls.Count >= (FailFromCall ?? 1))
        {
            throw Failure;
        }

        var keys = keywords.Select(KeywordText.Key).ToHashSet();
        var merged = CloseVariants
            .Where(p => keys.Contains(KeywordText.Key(p.Key)) && keys.Contains(KeywordText.Key(p.Value)))
            .ToDictionary(p => KeywordText.Key(p.Key), p => p.Value);
        var byKey = new Dictionary<string, KeywordMetrics>();
        foreach (var keyword in keywords)
        {
            if (Metrics(keyword) is { } metrics)
            {
                byKey[KeywordText.Key(keyword)] = metrics;
            }
        }

        foreach (var key in merged.Keys)
        {
            byKey.Remove(key);
        }

        return Task.FromResult(new KeywordMetricsLookup(byKey, merged));
    }

    public Task<KeywordIdeaPage> GetIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct) => Task.FromResult(Ideas);
}

internal sealed class FakeSearchQuerySource : ISearchQuerySource
{
    public IReadOnlyList<SearchQueryRow> Rows { get; set; } = [];

    public Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>(["sc-domain:example.vn"]);

    public Task<IReadOnlyList<SearchQueryRow>> GetQueriesAsync(string site, SearchPeriod period, CancellationToken ct) => Task.FromResult(Rows);
}

internal sealed class FakeLsiGenerator : ILsiGenerator
{
    public IReadOnlyList<string> Result { get; set; } = [];

    public AiModelChoice? LastModel { get; private set; }

    public Task<IReadOnlyList<string>> GenerateAsync(string keyword, AiModelChoice model, CancellationToken ct)
    {
        LastModel = model;
        return Task.FromResult(Result);
    }
}

internal sealed class FakeKeywordJudge : IKeywordJudge
{
    public List<IReadOnlyList<string>> Calls { get; } = [];

    /// <summary>Lô thứ mấy (đếm từ 1) bị lỗi.</summary>
    public int? FailOnCall { get; set; }

    public Task<IReadOnlyList<KeywordVerdict>> JudgeAsync(IReadOnlyList<string> keywords, string topic, AiModelChoice model, CancellationToken ct)
    {
        Calls.Add(keywords);
        return Calls.Count == FailOnCall
            ? Task.FromException<IReadOnlyList<KeywordVerdict>>(new KeywordSourceException("Gemini lỗi"))
            : Task.FromResult<IReadOnlyList<KeywordVerdict>>([.. keywords.Select(_ => KeywordVerdict.Keep)]);
    }
}

internal sealed class FakeKeywordGrouper : IKeywordGrouper
{
    /// <summary>Kết quả đề xuất theo từng lệnh; null là lệnh đó lỗi.</summary>
    public IReadOnlyList<string[]?> Proposals { get; set; } = [];

    public int? FailAssignOnCall { get; set; }

    public List<(IReadOnlyList<string> Keywords, IReadOnlyList<string> Known)> ProposeCalls { get; } = [];

    public List<IReadOnlyList<string>> AssignCalls { get; } = [];

    public Task<IReadOnlyList<string>> ProposeAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> knownGroups, AiModelChoice model, CancellationToken ct)
    {
        ProposeCalls.Add((keywords, [.. knownGroups]));
        return Proposals[ProposeCalls.Count - 1] is { } names
            ? Task.FromResult<IReadOnlyList<string>>(names)
            : Task.FromException<IReadOnlyList<string>>(new KeywordSourceException("Gemini lỗi"));
    }

    public Task<IReadOnlyList<int?>> AssignAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, CancellationToken ct)
    {
        AssignCalls.Add(keywords);
        return AssignCalls.Count == FailAssignOnCall
            ? Task.FromException<IReadOnlyList<int?>>(new KeywordSourceException("Gemini lỗi"))
            : Task.FromResult<IReadOnlyList<int?>>([.. keywords.Select(_ => (int?)0)]);
    }
}

internal sealed class FakeModelCatalog : IEnabledAiModels
{
    public IReadOnlyList<AiModelChoice> Models { get; set; } = [];

    public IReadOnlyList<AiModelChoice> ListEnabled() => Models;
}
