using ContentFactory.Ai;

namespace ContentFactory.Keywords.Application;

public enum KeywordVerdict
{
    /// <summary>AI chưa kiểm tra được (lô lỗi, hoặc AI bỏ sót từ này).</summary>
    Unchecked,
    Keep,
    Junk,
    OffTopic,
}

/// <summary>Kết quả một lô; <see cref="Start"/> là vị trí từ đầu tiên của lô trong danh sách đã gửi.</summary>
public sealed record AiFilterLot(int Number, int Total, int Start, IReadOnlyList<KeywordVerdict> Verdicts, string? Error);

public interface IKeywordJudge
{
    /// <summary>Trả về đúng số phần tử và đúng thứ tự của <paramref name="keywords"/>.</summary>
    Task<IReadOnlyList<KeywordVerdict>> JudgeAsync(IReadOnlyList<string> keywords, string topic, AiModelChoice model, CancellationToken ct);
}
