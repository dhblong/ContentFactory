using System.Globalization;
using System.Runtime.CompilerServices;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Application;

public sealed class KeywordService(
    IKeywordRepository repository,
    IKeywordMetricsSource metricsSource,
    ISearchQuerySource searchQueries,
    ILsiGenerator lsiGenerator,
    IKeywordJudge keywordJudge,
    IKeywordGrouper keywordGrouper,
    IEnabledAiModels modelCatalog,
    TimeProvider timeProvider) : IKeywordService
{
    /// <summary>Giới hạn của Google Ads: generateKeywordHistoricalMetrics nhận tối đa 10.000 từ mỗi lệnh.</summary>
    public const int MaxMetricsLotSize = 10_000;

    /// <summary>Số liệu Keyword Planner là trung bình theo tháng; tra lại sớm hơn chỉ tốn hạn mức.</summary>
    public static readonly TimeSpan MetricsMaxAge = TimeSpan.FromDays(30);

    /// <summary>Số từ gửi AI mỗi lần khi lọc từ khóa.</summary>
    public const int AiFilterLotSize = 250;

    /// <summary>Số từ gửi AI mỗi lần khi đề xuất nhóm; câu trả lời chỉ là vài tên nhóm nên gửi được nhiều hơn.</summary>
    public const int AiProposeLotSize = 500;

    public const int MaxGroupNameLength = 100;

    /// <summary>Số từ gửi một lệnh khi tra lượng tìm kiếm; mặc định gửi đầy lô để ít lệnh nhất.</summary>
    public int MetricsLotSize { get; init; } = MaxMetricsLotSize;

    private static readonly KeywordMetricsLookup NoMetrics =
        new(new Dictionary<string, KeywordMetrics>(), new Dictionary<string, string>());

    public Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct) => repository.ListAsync(ct);

    public Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct) => repository.ListGroupsAsync(ct);

    public Task<IReadOnlyList<string>> ListSearchConsoleSitesAsync(CancellationToken ct) => searchQueries.ListSitesAsync(ct);

    public async Task<ImportPreview> PreviewManualAsync(string text, IProgress<LookupProgress>? progress, CancellationToken ct)
    {
        var lines = KeywordText.Lines(text)
            .Select(line => (line, (KeywordMetrics?)null, (SearchStats?)null))
            .ToList();
        return await BuildWithLookupAsync(lines, progress, ct);
    }

    public async Task<ImportPreview> PreviewIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct)
    {
        var page = await metricsSource.GetIdeasAsync(seed, pageToken, ct);
        var items = page.Ideas.Select(i => (i.Text, (KeywordMetrics?)i.Metrics, (SearchStats?)null)).ToList();
        var existing = await ExistingKeysAsync(items.Select(i => i.Text), ct);
        return new ImportPreview(KeywordImportPreview.Build(items, existing, null), null, page.NextPageToken);
    }

    public async Task<ImportPreview> PreviewSearchConsoleAsync(string site, SearchPeriod period, long minImpressions, IProgress<LookupProgress>? progress, CancellationToken ct)
    {
        var rows = await searchQueries.GetQueriesAsync(site, period, ct);
        var items = rows
            .Where(r => r.Impressions >= minImpressions)
            .Select(r => (r.Query, (KeywordMetrics?)null, (SearchStats?)new SearchStats(r.Impressions, r.Clicks, r.Position)))
            .ToList();
        return await BuildWithLookupAsync(items, progress, ct);
    }

    public async Task<ImportResult> ImportAsync(IReadOnlyList<KeywordCandidate> chosen, KeywordSource source, string? groupName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var toSave = chosen
            .Where(c => c.Selectable)
            .Select(c => new NewKeyword(c.Text, c.Status == CandidateStatus.Merged ? KeywordMetrics.Empty : c.Metrics, source))
            .ToList();
        // Nhóm được tạo cùng giao dịch với từ khóa, và chỉ khi có từ khóa mới được thêm.
        var group = string.IsNullOrWhiteSpace(groupName) ? null : CheckGroupName(groupName);
        var ids = toSave.Count == 0 ? [] : await repository.AddAsync(toSave, group, Now, ct);
        return new ImportResult(ids.Count, chosen.Count - ids.Count, ids);
    }

    public async IAsyncEnumerable<AiFilterLot> FilterWithAiAsync(
        IReadOnlyList<string> keywords, string topic, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        var total = (keywords.Count + AiFilterLotSize - 1) / AiFilterLotSize;
        var number = 0;
        foreach (var lot in keywords.Chunk(AiFilterLotSize))
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<KeywordVerdict> verdicts;
            string? error = null;
            try
            {
                verdicts = await keywordJudge.JudgeAsync(lot, topic, model, ct);
            }
            catch (KeywordSourceException ex)
            {
                verdicts = [.. lot.Select(_ => KeywordVerdict.Unchecked)];
                error = ex.Message;
            }

            yield return new AiFilterLot(number + 1, total, number * AiFilterLotSize, verdicts, error);
            number++;
        }
    }

    public async IAsyncEnumerable<GroupProposalLot> ProposeGroupsAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> existingGroups, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(existingGroups);
        var known = existingGroups.ToList();
        var keys = known.Select(KeywordText.Key).ToHashSet(StringComparer.Ordinal);
        var total = (keywords.Count + AiProposeLotSize - 1) / AiProposeLotSize;
        var number = 0;
        foreach (var lot in keywords.Chunk(AiProposeLotSize))
        {
            ct.ThrowIfCancellationRequested();
            List<string> added = [];
            string? error = null;
            try
            {
                foreach (var name in (await keywordGrouper.ProposeAsync(lot, known, model, ct)).Select(KeywordText.Clean))
                {
                    if (name.Length is > 0 and <= MaxGroupNameLength && keys.Add(KeywordText.Key(name)))
                    {
                        added.Add(name);
                    }
                }
            }
            catch (KeywordSourceException ex)
            {
                error = ex.Message;
            }

            known.AddRange(added);
            yield return new GroupProposalLot(++number, total, added, error);
        }
    }

    public async IAsyncEnumerable<GroupAssignLot> AssignGroupsWithAiAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        var total = (keywords.Count + AiFilterLotSize - 1) / AiFilterLotSize;
        var number = 0;
        foreach (var lot in keywords.Chunk(AiFilterLotSize))
        {
            ct.ThrowIfCancellationRequested();
            IReadOnlyList<int?> indexes;
            string? error = null;
            try
            {
                indexes = await keywordGrouper.AssignAsync(lot, groups, model, ct);
            }
            catch (KeywordSourceException ex)
            {
                indexes = new int?[lot.Length];
                error = ex.Message;
            }

            yield return new GroupAssignLot(number + 1, total, number * AiFilterLotSize, indexes, error);
            number++;
        }
    }

    public async Task RefreshMetricsAsync(IReadOnlyList<long> ids, IProgress<int>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var keywords = await ListByIdsAsync(ids, ct);
        await RefreshAsync(keywords, done => progress?.Report(done), ct);
    }

    public async Task<RefreshResult> RefreshStaleMetricsAsync(IReadOnlyList<long> ids, IProgress<RefreshProgress>? progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var keywords = await ListByIdsAsync(ids, ct);
        var cutoff = Now - MetricsMaxAge;
        var stale = keywords.Where(k => k.MetricsUpdatedAt is not { } at || at < cutoff).ToList();
        if (stale.Count > 0)
        {
            progress?.Report(new RefreshProgress(0, stale.Count));
            await RefreshAsync(stale, done => progress?.Report(new RefreshProgress(done, stale.Count)), ct);
        }

        return new RefreshResult(stale.Count, keywords.Count - stale.Count);
    }

    private async Task<List<KeywordDto>> ListByIdsAsync(IReadOnlyList<long> ids, CancellationToken ct)
    {
        var wanted = ids.ToHashSet();
        return [.. (await repository.ListAsync(ct)).Where(k => wanted.Contains(k.Id))];
    }

    private async Task RefreshAsync(IReadOnlyList<KeywordDto> keywords, Action<int> report, CancellationToken ct)
    {
        var lsi = await repository.ListLsiForAsync([.. keywords.Select(k => k.Id)], ct);

        // Từ khóa trước, LSI sau, không bao giờ chung một lệnh: Google gộp biến thể gần nhau trong cùng lệnh, và nếu nó chọn
        // một LSI làm đại diện thì từ khóa chính sẽ mất số liệu. Mỗi lô lưu ngay để bấm Hủy giữa chừng vẫn giữ phần đã tra.
        var processedKeywords = 0;
        foreach (var lot in keywords.Chunk(MetricsLotSize))
        {
            ct.ThrowIfCancellationRequested();
            var lookup = await metricsSource.GetMetricsAsync([.. lot.Select(k => k.Text).Distinct()], ct);
            await repository.UpdateMetricsAsync([.. lot.Select(k => (k.Id, MetricsFor(lookup, k.Text)))], Now, ct);
            processedKeywords += lot.Length;
            report(processedKeywords);
        }

        // LSI của mọi từ khóa gom chung lô; cùng một LSI ở nhiều từ khóa chỉ gửi một lần.
        foreach (var lot in lsi.DistinctBy(l => KeywordText.Key(l.Text), StringComparer.Ordinal).Chunk(MetricsLotSize))
        {
            ct.ThrowIfCancellationRequested();
            var texts = lot.Select(l => KeywordText.Key(l.Text)).ToHashSet(StringComparer.Ordinal);
            var lookup = await metricsSource.GetMetricsAsync([.. lot.Select(l => l.Text)], ct);
            await repository.UpdateLsiMetricsAsync(
                [.. lsi.Where(l => texts.Contains(KeywordText.Key(l.Text))).Select(l => (l.LsiId, MetricsFor(lookup, l.Text).AvgMonthlySearches))], ct);
        }
    }

    public Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct) => repository.DeleteAsync(ids, ct);

    public async Task AssignAsync(IReadOnlyList<long> ids, string groupName, CancellationToken ct)
    {
        var groupId = await repository.GetOrCreateGroupAsync(CheckGroupName(groupName), ct);
        await repository.AssignAsync(ids, groupId, ct);
    }

    public Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct) => repository.UnassignAsync(ids, groupId, ct);

    public async Task RenameGroupAsync(int groupId, string name, CancellationToken ct)
    {
        var cleaned = CheckGroupName(name);
        var groups = await repository.ListGroupsAsync(ct);
        if (groups.Any(g => g.Id != groupId && string.Equals(g.Name, cleaned, StringComparison.Ordinal)))
        {
            throw new KeywordSourceException($"Đã có nhóm tên \"{cleaned}\".");
        }

        await repository.RenameGroupAsync(groupId, cleaned, ct);
    }

    public Task DeleteGroupAsync(int groupId, CancellationToken ct) => repository.DeleteGroupAsync(groupId, ct);

    public Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct) => repository.ListLsiAsync(keywordId, ct);

    public IReadOnlyList<AiModelChoice> ListAiModels() => modelCatalog.ListEnabled();

    public async Task<IReadOnlyList<LsiCandidate>> GenerateLsiAsync(long keywordId, AiModelChoice model, CancellationToken ct)
    {
        var keyword = (await repository.ListAsync(ct)).FirstOrDefault(k => k.Id == keywordId)
            ?? throw new KeywordSourceException("Không tìm thấy từ khóa này. Có thể nó vừa bị xóa.");
        var generated = await lsiGenerator.GenerateAsync(keyword.Text, model, ct);
        var saved = (await repository.ListLsiAsync(keywordId, ct)).Select(l => KeywordText.Key(l.Text)).ToHashSet(StringComparer.Ordinal);

        KeywordMetricsLookup lookup;
        try
        {
            lookup = generated.Count == 0 ? NoMetrics : await metricsSource.GetMetricsAsync(generated, ct);
        }
        catch (KeywordSourceException)
        {
            lookup = NoMetrics;
        }

        return [.. generated.Select(text => new LsiCandidate(text, MetricsFor(lookup, text).AvgMonthlySearches, saved.Contains(KeywordText.Key(text))))];
    }

    public async Task SaveLsiAsync(long keywordId, IReadOnlyList<LsiCandidate> chosen, LsiSource source, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var items = chosen.Where(c => !c.AlreadySaved).Select(c => new NewLsi(c.Text, c.AvgMonthlySearches, source)).ToList();
        if (items.Count > 0)
        {
            await repository.AddLsiAsync(keywordId, items, Now, ct);
        }
    }

    public Task DeleteLsiAsync(long lsiId, CancellationToken ct) => repository.DeleteLsiAsync(lsiId, ct);

    public async Task<LsiLookup> LoadLsiLookupAsync(CancellationToken ct) => new(await repository.LsiByKeywordKeyAsync(ct));

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    private async Task<ImportPreview> BuildWithLookupAsync(
        IReadOnlyList<(string Text, KeywordMetrics? Metrics, SearchStats? Search)> items, IProgress<LookupProgress>? progress, CancellationToken ct)
    {
        var existing = await ExistingKeysAsync(items.Select(i => i.Text), ct);
        var toLookUp = items
            .Select(i => KeywordText.Clean(i.Text))
            .Where(text => KeywordText.IsValid(text) && !KeywordJunk.IsStrange(text))
            .DistinctBy(KeywordText.Key, StringComparer.Ordinal)
            .Where(text => !existing.Contains(KeywordText.Key(text)))
            .ToList();

        var byKey = new Dictionary<string, KeywordMetrics>(StringComparer.Ordinal);
        var mergedInto = new Dictionary<string, string>(StringComparer.Ordinal);
        string? warning = null;
        var lookedUp = 0;
        var lots = (toLookUp.Count + MetricsLotSize - 1) / MetricsLotSize;
        var lotsDone = 0;
        if (lots > 0)
        {
            progress?.Report(new LookupProgress(0, lots));
        }

        try
        {
            foreach (var lot in toLookUp.Chunk(MetricsLotSize))
            {
                var lookup = await metricsSource.GetMetricsAsync(lot, ct);
                lookedUp += lot.Length;
                progress?.Report(new LookupProgress(++lotsDone, lots));
                foreach (var (key, metrics) in lookup.ByKey)
                {
                    byKey[key] = metrics;
                }

                foreach (var (key, representative) in lookup.MergedInto)
                {
                    mergedInto[key] = representative;
                }
            }
        }
        catch (KeywordSourceException ex)
        {
            // Giữ số liệu của các lô đã tra xong; chỉ phần còn lại để trống.
            var vi = CultureInfo.GetCultureInfo("vi-VN");
            warning = lookedUp == 0
                ? $"Không tra được lượng tìm kiếm: {ex.Message}. Có thể bấm Cập nhật số liệu sau."
                : string.Create(vi, $"Không tra được lượng tìm kiếm cho {toLookUp.Count - lookedUp:N0}/{toLookUp.Count:N0} từ: {ex.Message}. Có thể bấm Cập nhật số liệu sau.");
        }

        var candidates = KeywordImportPreview.Build(items, existing, new KeywordMetricsLookup(byKey, mergedInto));
        return new ImportPreview(candidates, warning, null);
    }

    private async Task<IReadOnlySet<string>> ExistingKeysAsync(IEnumerable<string> texts, CancellationToken ct)
    {
        var keys = texts.Select(KeywordText.Clean).Where(KeywordText.IsValid).Select(KeywordText.Key).Distinct(StringComparer.Ordinal).ToList();
        return keys.Count == 0 ? new HashSet<string>() : await repository.ExistingKeysAsync(keys, ct);
    }

    private static string CheckGroupName(string name)
    {
        var cleaned = KeywordText.Clean(name);
        return cleaned.Length <= MaxGroupNameLength
            ? cleaned
            : throw new KeywordSourceException($"Tên nhóm tối đa {MaxGroupNameLength} ký tự.");
    }

    private static KeywordMetrics MetricsFor(KeywordMetricsLookup lookup, string text)
    {
        var key = KeywordText.Key(text);
        return !lookup.MergedInto.ContainsKey(key) && lookup.ByKey.TryGetValue(key, out var metrics) ? metrics : KeywordMetrics.Empty;
    }
}
