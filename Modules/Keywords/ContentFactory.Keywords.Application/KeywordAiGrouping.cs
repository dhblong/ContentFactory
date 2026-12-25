using ContentFactory.Ai;

namespace ContentFactory.Keywords.Application;

/// <summary><see cref="NewGroups"/>: các nhóm mới lô này đề xuất thêm, không trùng nhóm đã biết.</summary>
public sealed record GroupProposalLot(int Number, int Total, IReadOnlyList<string> NewGroups, string? Error);

/// <summary><see cref="GroupIndexes"/>: vị trí nhóm của từng từ trong danh sách nhóm đã gửi; null là chưa xếp được.</summary>
public sealed record GroupAssignLot(int Number, int Total, int Start, IReadOnlyList<int?> GroupIndexes, string? Error);

public interface IKeywordGrouper
{
    /// <summary>Đề xuất các nhóm chủ đề còn thiếu so với <paramref name="knownGroups"/>.</summary>
    Task<IReadOnlyList<string>> ProposeAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> knownGroups, AiModelChoice model, CancellationToken ct);

    /// <summary>Trả về đúng số phần tử và đúng thứ tự của <paramref name="keywords"/>.</summary>
    Task<IReadOnlyList<int?>> AssignAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> groups, AiModelChoice model, CancellationToken ct);
}
