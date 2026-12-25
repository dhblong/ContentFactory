using ContentFactory.Ai;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Application;

/// <summary>Số liệu tra được, khóa theo <see cref="KeywordText.Key"/>. MergedInto: biến thể → từ đại diện.</summary>
public sealed record KeywordMetricsLookup(
    IReadOnlyDictionary<string, KeywordMetrics> ByKey,
    IReadOnlyDictionary<string, string> MergedInto);

public enum KeywordSeedKind
{
    Keywords,
    Url,
    Site,
}

public sealed record KeywordIdeaSeed(KeywordSeedKind Kind, IReadOnlyList<string> Keywords, string? Url, string? Site);

public sealed record KeywordIdea(string Text, KeywordMetrics Metrics);

public sealed record KeywordIdeaPage(IReadOnlyList<KeywordIdea> Ideas, string? NextPageToken);

public enum SearchPeriod
{
    Days28,
    Months3,
    Months12,
}

public sealed record SearchQueryRow(string Query, long Impressions, long Clicks, double Position);

/// <summary>Lỗi từ nguồn bên ngoài; thông điệp đã là tiếng Việt để hiện thẳng cho người dùng.</summary>
public sealed class KeywordSourceException(string message, Exception? inner = null) : Exception(message, inner);

public interface IKeywordMetricsSource
{
    Task<KeywordMetricsLookup> GetMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct);

    Task<KeywordIdeaPage> GetIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct);
}

public interface ISearchQuerySource
{
    Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct);

    Task<IReadOnlyList<SearchQueryRow>> GetQueriesAsync(string site, SearchPeriod period, CancellationToken ct);
}

public interface ILsiGenerator
{
    Task<IReadOnlyList<string>> GenerateAsync(string keyword, AiModelChoice model, CancellationToken ct);
}
