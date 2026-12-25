using ContentFactory.Ai;

namespace ContentFactory.BusinessFacts.Application;

public interface IBusinessFactRepository
{
    Task<IReadOnlyList<BusinessProfileDto>> ListAsync(CancellationToken ct);

    Task AddAsync(Guid id, string name, DateTime now, CancellationToken ct);

    /// <summary>Các lệnh sửa trả về false khi dòng không còn tồn tại.</summary>
    Task<bool> RenameAsync(Guid id, string name, DateTime now, CancellationToken ct);

    Task<bool> SaveInfoAsync(Guid id, BusinessInfo info, DateTime now, CancellationToken ct);

    Task DeleteAsync(Guid id, CancellationToken ct);

    /// <summary>Theo thứ tự thêm vào.</summary>
    Task<IReadOnlyList<FactDto>> ListFactsAsync(Guid profileId, CancellationToken ct);

    Task AddFactAsync(Guid profileId, FactDto fact, DateTime now, CancellationToken ct);

    Task<bool> UpdateFactAsync(FactDto fact, DateTime now, CancellationToken ct);

    Task DeleteFactAsync(Guid id, CancellationToken ct);
}

/// <summary>Mục AI đề xuất, chưa đối chiếu với tài liệu.</summary>
public sealed record FactSuggestion(FactKind Kind, string Name, string Content, IReadOnlyList<string> UsedFor, string Quote);

public interface IFactExtractor
{
    /// <exception cref="AiException">AI lỗi hoặc trả lời không dùng được.</exception>
    Task<IReadOnlyList<FactSuggestion>> ExtractAsync(string document, AiModelChoice model, CancellationToken ct);
}
