using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Kho từ khóa giả, giữ dữ liệu trong bộ nhớ, cho các test ở Shell.</summary>
internal sealed class FakeKeywordService : IKeywordService
{
    private long _nextId = 1;
    private long _nextLsiId = 1;

    public List<KeywordDto> Keywords { get; } = [];

    public List<KeywordGroupDto> Groups { get; } = [];

    public Dictionary<long, List<LsiDto>> LsiByKeyword { get; } = [];

    /// <summary>LSI theo từ khóa chính dùng cho <see cref="LoadLsiLookupAsync"/> (bộ chấm SEO).</summary>
    public Dictionary<string, IReadOnlyList<string>> Lsi { get; } = [];

    public Exception? LsiLoadError { get; set; }

    public int LsiLoads { get; private set; }

    public List<AiModelChoice> AiModels { get; } = [];

    public List<LsiCandidate> Generated { get; set; } = [];

    public Exception? GenerateError { get; set; }

    public List<(long KeywordId, AiModelChoice Model)> GenerateCalls { get; } = [];

    public List<(long KeywordId, IReadOnlyList<LsiCandidate> Chosen, LsiSource Source)> SavedLsi { get; } = [];

    public List<IReadOnlyList<long>> Deleted { get; } = [];

    public List<(IReadOnlyList<long> Ids, string Group)> Assigned { get; } = [];

    public List<(IReadOnlyList<long> Ids, int GroupId)> Unassigned { get; } = [];

    /// <summary>Khi đặt, lệnh cập nhật số liệu chờ tới khi task này xong (để thử nút Hủy).</summary>
    public TaskCompletionSource? RefreshGate { get; set; }

    public Exception? RefreshError { get; set; }

    public List<IReadOnlyList<long>> Refreshed { get; } = [];

    public List<IReadOnlyList<long>> StaleRefreshed { get; } = [];

    /// <summary>Kết quả <see cref="RefreshStaleMetricsAsync"/>; null thì coi mọi từ đều cũ.</summary>
    public RefreshResult? StaleResult { get; set; }

    public Func<string, ImportPreview>? ManualPreview { get; set; }

    public Func<KeywordIdeaSeed, string?, ImportPreview>? IdeasPreview { get; set; }

    public Func<string, SearchPeriod, long, ImportPreview>? SearchConsolePreview { get; set; }

    public List<string> Sites { get; } = [];

    public Exception? SitesError { get; set; }

    public int SitesLoads { get; private set; }

    /// <summary>Khi đặt, mọi lệnh xem trước chờ tới khi task này xong (để thử nút Hủy).</summary>
    public TaskCompletionSource? PreviewGate { get; set; }

    public Exception? PreviewError { get; set; }

    public List<(KeywordIdeaSeed Seed, string? PageToken)> IdeaCalls { get; } = [];

    public List<(IReadOnlyList<KeywordCandidate> Chosen, KeywordSource Source, string? Group)> Imports { get; } = [];

    public KeywordDto Add(string text, long? volume, params int[] groups)
    {
        var dto = new KeywordDto(_nextId++, text, KeywordMetrics.Empty with { AvgMonthlySearches = volume }, KeywordSource.Manual, null, 0, groups);
        Keywords.Add(dto);
        return dto;
    }

    public KeywordGroupDto AddGroup(string name)
    {
        var group = new KeywordGroupDto(Groups.Count + 1, name);
        Groups.Add(group);
        return group;
    }

    public void AddLsi(long keywordId, params string[] texts)
    {
        var list = LsiByKeyword.TryGetValue(keywordId, out var l) ? l : LsiByKeyword[keywordId] = [];
        list.AddRange(texts.Select(t => new LsiDto(_nextLsiId++, t, null, LsiSource.Ai)));
        var index = Keywords.FindIndex(k => k.Id == keywordId);
        Keywords[index] = Keywords[index] with { LsiCount = list.Count };
    }

    public Task<LsiLookup> LoadLsiLookupAsync(CancellationToken ct)
    {
        LsiLoads++;
        return LsiLoadError is null
            ? Task.FromResult(new LsiLookup(Lsi.ToDictionary(p => KeywordText.Key(p.Key), p => p.Value)))
            : Task.FromException<LsiLookup>(LsiLoadError);
    }

    public Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeywordDto>>([.. Keywords]);

    public Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<KeywordGroupDto>>([.. Groups]);

    /// <summary>Tiến độ báo ra trước khi chờ <see cref="PreviewGate"/>.</summary>
    public List<LookupProgress> ManualProgress { get; } = [];

    public Task<ImportPreview> PreviewManualAsync(string text, IProgress<LookupProgress>? progress, CancellationToken ct)
    {
        ManualProgress.ForEach(p => progress?.Report(p));
        return PreviewAsync(() => (ManualPreview ?? throw new NotSupportedException())(text), ct);
    }

    public Task<ImportPreview> PreviewIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct)
    {
        IdeaCalls.Add((seed, pageToken));
        return PreviewAsync(() => (IdeasPreview ?? throw new NotSupportedException())(seed, pageToken), ct);
    }

    public Task<ImportPreview> PreviewSearchConsoleAsync(string site, SearchPeriod period, long minImpressions, IProgress<LookupProgress>? progress, CancellationToken ct) =>
        PreviewAsync(() => (SearchConsolePreview ?? throw new NotSupportedException())(site, period, minImpressions), ct);

    public Task<IReadOnlyList<string>> ListSearchConsoleSitesAsync(CancellationToken ct)
    {
        SitesLoads++;
        return SitesError is null ? Task.FromResult<IReadOnlyList<string>>([.. Sites]) : Task.FromException<IReadOnlyList<string>>(SitesError);
    }

    private async Task<ImportPreview> PreviewAsync(Func<ImportPreview> build, CancellationToken ct)
    {
        if (PreviewGate is not null)
        {
            await PreviewGate.Task.WaitAsync(ct);
        }

        return PreviewError is null ? build() : throw PreviewError;
    }

    public List<(IReadOnlyList<string> Keywords, string Topic, AiModelChoice Model)> FilterCalls { get; } = [];

    /// <summary>Các lô trả về khi lọc bằng AI.</summary>
    public List<AiFilterLot> FilterLots { get; } = [];

    /// <summary>Khi đặt, mọi lô từ lô thứ 2 chờ tới khi task này xong.</summary>
    public TaskCompletionSource? FilterGate { get; set; }

    public async IAsyncEnumerable<AiFilterLot> FilterWithAiAsync(
        IReadOnlyList<string> keywords, string topic, AiModelChoice model, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        FilterCalls.Add((keywords, topic, model));
        foreach (var lot in FilterLots)
        {
            if (lot.Number > 1 && FilterGate is not null)
            {
                await FilterGate.Task.WaitAsync(ct);
            }

            yield return lot;
        }
    }

    public List<GroupProposalLot> ProposalLots { get; } = [];

    public List<GroupAssignLot> AssignLots { get; } = [];

    public List<(IReadOnlyList<string> Keywords, IReadOnlyList<string> Groups)> ProposeCalls { get; } = [];

    public List<(IReadOnlyList<string> Keywords, IReadOnlyList<string> Groups)> GroupAssignCalls { get; } = [];

    /// <summary>Khi đặt, lô thứ 2 trở đi của cả hai bước gom nhóm chờ tới khi task này xong.</summary>
    public TaskCompletionSource? GroupGate { get; set; }

    public Exception? AssignError { get; set; }

    public async IAsyncEnumerable<GroupProposalLot> ProposeGroupsAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> existingGroups, AiModelChoice model, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        ProposeCalls.Add((keywords, existingGroups));
        foreach (var lot in ProposalLots)
        {
            if (lot.Number > 1 && GroupGate is not null)
            {
                await GroupGate.Task.WaitAsync(ct);
            }

            yield return lot;
        }
    }

    public async IAsyncEnumerable<GroupAssignLot> AssignGroupsWithAiAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        GroupAssignCalls.Add((keywords, groups));
        foreach (var lot in AssignLots)
        {
            if (lot.Number > 1 && GroupGate is not null)
            {
                await GroupGate.Task.WaitAsync(ct);
            }

            yield return lot;
        }
    }

    public TaskCompletionSource? ImportGate { get; set; }

    public async Task<ImportResult> ImportAsync(IReadOnlyList<KeywordCandidate> chosen, KeywordSource source, string? groupName, CancellationToken ct)
    {
        Imports.Add((chosen, source, groupName));
        if (ImportGate is not null)
        {
            await ImportGate.Task.WaitAsync(ct);
        }

        var ids = chosen.Select(c => Add(c.Text, c.Metrics.AvgMonthlySearches).Id).ToList();
        return new ImportResult(ids.Count, 0, ids);
    }

    public async Task RefreshMetricsAsync(IReadOnlyList<long> ids, IProgress<int>? progress, CancellationToken ct)
    {
        Refreshed.Add(ids);
        if (RefreshError is not null)
        {
            throw RefreshError;
        }

        progress?.Report(0);
        if (RefreshGate is not null)
        {
            await RefreshGate.Task.WaitAsync(ct);
        }

        progress?.Report(ids.Count);
    }

    public async Task<RefreshResult> RefreshStaleMetricsAsync(IReadOnlyList<long> ids, IProgress<RefreshProgress>? progress, CancellationToken ct)
    {
        StaleRefreshed.Add(ids);
        if (RefreshError is not null)
        {
            throw RefreshError;
        }

        var result = StaleResult ?? new RefreshResult(ids.Count, 0);
        progress?.Report(new RefreshProgress(0, result.Refreshed));
        if (RefreshGate is not null)
        {
            await RefreshGate.Task.WaitAsync(ct);
        }

        progress?.Report(new RefreshProgress(result.Refreshed, result.Refreshed));
        return result;
    }

    /// <summary>Như kho thật: trả về số LSI bị xóa theo.</summary>
    public Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct)
    {
        Deleted.Add(ids);
        var removedLsi = ids.Sum(id => LsiByKeyword.Remove(id, out var list) ? list.Count : 0);
        Keywords.RemoveAll(k => ids.Contains(k.Id));
        return Task.FromResult(removedLsi);
    }

    public Task AssignAsync(IReadOnlyList<long> ids, string groupName, CancellationToken ct)
    {
        if (AssignError is not null)
        {
            return Task.FromException(AssignError);
        }

        Assigned.Add((ids, groupName));
        var group = Groups.FirstOrDefault(g => g.Name == groupName) ?? AddGroup(groupName);
        for (var i = 0; i < Keywords.Count; i++)
        {
            if (ids.Contains(Keywords[i].Id) && !Keywords[i].GroupIds.Contains(group.Id))
            {
                Keywords[i] = Keywords[i] with { GroupIds = [.. Keywords[i].GroupIds, group.Id] };
            }
        }

        return Task.CompletedTask;
    }

    public Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        Unassigned.Add((ids, groupId));
        for (var i = 0; i < Keywords.Count; i++)
        {
            if (ids.Contains(Keywords[i].Id))
            {
                Keywords[i] = Keywords[i] with { GroupIds = [.. Keywords[i].GroupIds.Where(g => g != groupId)] };
            }
        }

        return Task.CompletedTask;
    }

    public Task RenameGroupAsync(int groupId, string name, CancellationToken ct)
    {
        var index = Groups.FindIndex(g => g.Id == groupId);
        Groups[index] = Groups[index] with { Name = name };
        return Task.CompletedTask;
    }

    public Task DeleteGroupAsync(int groupId, CancellationToken ct)
    {
        Groups.RemoveAll(g => g.Id == groupId);
        return UnassignAsync([.. Keywords.Select(k => k.Id)], groupId, ct);
    }

    public Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LsiDto>>(LsiByKeyword.TryGetValue(keywordId, out var list) ? [.. list] : []);

    public IReadOnlyList<AiModelChoice> ListAiModels() => [.. AiModels];

    public Task<IReadOnlyList<LsiCandidate>> GenerateLsiAsync(long keywordId, AiModelChoice model, CancellationToken ct)
    {
        GenerateCalls.Add((keywordId, model));
        return GenerateError is null ? Task.FromResult<IReadOnlyList<LsiCandidate>>([.. Generated]) : Task.FromException<IReadOnlyList<LsiCandidate>>(GenerateError);
    }

    public Task SaveLsiAsync(long keywordId, IReadOnlyList<LsiCandidate> chosen, LsiSource source, CancellationToken ct)
    {
        SavedLsi.Add((keywordId, chosen, source));
        AddLsi(keywordId, [.. chosen.Select(c => c.Text)]);
        return Task.CompletedTask;
    }

    public Task DeleteLsiAsync(long lsiId, CancellationToken ct)
    {
        foreach (var (keywordId, list) in LsiByKeyword)
        {
            if (list.RemoveAll(l => l.Id == lsiId) > 0)
            {
                var index = Keywords.FindIndex(k => k.Id == keywordId);
                Keywords[index] = Keywords[index] with { LsiCount = list.Count };
            }
        }

        return Task.CompletedTask;
    }
}
