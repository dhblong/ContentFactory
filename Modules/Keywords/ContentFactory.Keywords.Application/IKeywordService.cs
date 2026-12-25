using ContentFactory.Ai;
using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Keywords.Application;

public interface IKeywordService
{
    Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct);

    Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct);

    /// <summary>Báo tiến độ theo lô tra lượng tìm kiếm (tối đa 10.000 từ một lô).</summary>
    Task<ImportPreview> PreviewManualAsync(string text, IProgress<LookupProgress>? progress, CancellationToken ct);

    Task<ImportPreview> PreviewIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct);

    Task<ImportPreview> PreviewSearchConsoleAsync(string site, SearchPeriod period, long minImpressions, IProgress<LookupProgress>? progress, CancellationToken ct);

    Task<IReadOnlyList<string>> ListSearchConsoleSitesAsync(CancellationToken ct);

    Task<ImportResult> ImportAsync(IReadOnlyList<KeywordCandidate> chosen, KeywordSource source, string? groupName, CancellationToken ct);

    /// <summary>
    /// Nhờ AI phân loại từ khóa, 250 từ một lần, trả từng lô ngay khi xong nên hủy giữa chừng vẫn giữ được các lô trước.
    /// Lô lỗi được trả về với <see cref="AiFilterLot.Error"/> và các lô sau vẫn chạy. Chủ đề trống: chỉ tìm từ rác.
    /// </summary>
    IAsyncEnumerable<AiFilterLot> FilterWithAiAsync(IReadOnlyList<string> keywords, string topic, AiModelChoice model, CancellationToken ct);

    /// <summary>Nhờ AI đề xuất nhóm chủ đề, 500 từ một lần; lô sau biết các nhóm lô trước đã đề xuất nên không sinh nhóm trùng ý.</summary>
    IAsyncEnumerable<GroupProposalLot> ProposeGroupsAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> existingGroups, AiModelChoice model, CancellationToken ct);

    /// <summary>Nhờ AI xếp từng từ vào một trong các nhóm đã chốt, 250 từ một lần. Không lưu gì.</summary>
    IAsyncEnumerable<GroupAssignLot> AssignGroupsWithAiAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, CancellationToken ct);

    /// <summary>Tra lại số liệu mọi từ đã cho (kèm LSI của chúng), bất kể lần cập nhật trước.</summary>
    Task RefreshMetricsAsync(IReadOnlyList<long> ids, IProgress<int>? progress, CancellationToken ct);

    /// <summary>Như <see cref="RefreshMetricsAsync"/> nhưng chỉ gửi các từ chưa có số liệu hoặc cập nhật quá 30 ngày.</summary>
    Task<RefreshResult> RefreshStaleMetricsAsync(IReadOnlyList<long> ids, IProgress<RefreshProgress>? progress, CancellationToken ct);

    /// <summary>Xóa các từ khóa cùng LSI của chúng; trả về số LSI bị xóa theo (không phải số từ khóa).</summary>
    Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct);

    Task AssignAsync(IReadOnlyList<long> ids, string groupName, CancellationToken ct);

    Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct);

    Task RenameGroupAsync(int groupId, string name, CancellationToken ct);

    Task DeleteGroupAsync(int groupId, CancellationToken ct);

    Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct);

    IReadOnlyList<AiModelChoice> ListAiModels();

    Task<IReadOnlyList<LsiCandidate>> GenerateLsiAsync(long keywordId, AiModelChoice model, CancellationToken ct);

    Task SaveLsiAsync(long keywordId, IReadOnlyList<LsiCandidate> chosen, LsiSource source, CancellationToken ct);

    Task DeleteLsiAsync(long lsiId, CancellationToken ct);

    Task<LsiLookup> LoadLsiLookupAsync(CancellationToken ct);
}
