using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Application;

/// <summary>LSI đã lưu, tra theo từ khóa chính (chuẩn hóa bằng <see cref="KeywordText.Key"/>).</summary>
public sealed class LsiLookup(IReadOnlyDictionary<string, IReadOnlyList<string>> byKey)
{
    public static LsiLookup Empty { get; } = new(new Dictionary<string, IReadOnlyList<string>>());

    public IReadOnlyList<string> For(string? keyword) =>
        string.IsNullOrWhiteSpace(keyword) || !byKey.TryGetValue(KeywordText.Key(keyword), out var lsi) ? [] : lsi;
}
