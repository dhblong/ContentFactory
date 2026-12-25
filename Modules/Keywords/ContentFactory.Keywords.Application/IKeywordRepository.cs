using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Keywords.Application;

public sealed record NewKeyword(string Text, KeywordMetrics Metrics, KeywordSource Source);

public sealed record NewLsi(string Text, long? AvgMonthlySearches, LsiSource Source);

public interface IKeywordRepository
{
    Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct);

    Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct);

    /// <summary>Bỏ qua từ đã có (theo text_key); trả về id của các từ thực sự được thêm, theo thứ tự đầu vào.</summary>
    Task<IReadOnlyList<long>> AddAsync(IReadOnlyList<NewKeyword> keywords, string? groupName, DateTime now, CancellationToken ct);

    Task UpdateMetricsAsync(IReadOnlyList<(long Id, KeywordMetrics Metrics)> rows, DateTime now, CancellationToken ct);

    /// <summary>Xóa từ khóa (kèm LSI và thành viên nhóm); trả về số LSI bị xóa theo.</summary>
    Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct);

    Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct);

    Task<int> GetOrCreateGroupAsync(string name, CancellationToken ct);

    Task RenameGroupAsync(int id, string name, CancellationToken ct);

    Task DeleteGroupAsync(int id, CancellationToken ct);

    Task AssignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct);

    Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct);

    Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct);

    Task AddLsiAsync(long keywordId, IReadOnlyList<NewLsi> items, DateTime now, CancellationToken ct);

    Task DeleteLsiAsync(long lsiId, CancellationToken ct);

    Task UpdateLsiMetricsAsync(IReadOnlyList<(long LsiId, long? AvgMonthlySearches)> rows, CancellationToken ct);

    Task<IReadOnlyList<(long LsiId, long KeywordId, string Text)>> ListLsiForAsync(IReadOnlyList<long> keywordIds, CancellationToken ct);

    Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LsiByKeywordKeyAsync(CancellationToken ct);
}
