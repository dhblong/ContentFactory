
namespace ContentFactory.Keywords.Application.Contracts;

public sealed record KeywordDto(
    long Id,
    string Text,
    KeywordMetrics Metrics,
    KeywordSource Source,
    DateTime? MetricsUpdatedAt,
    int LsiCount,
    IReadOnlyList<int> GroupIds);

public sealed record KeywordGroupDto(int Id, string Name);

public sealed record LsiDto(long Id, string Text, long? AvgMonthlySearches, LsiSource Source);

public enum CandidateStatus
{
    New,
    Existing,
    Merged,
    Invalid,

    /// <summary>Có ký tự lạ, URL, toán tử tìm kiếm…; mặc định không chọn nhưng người dùng vẫn chọn lại được.</summary>
    Strange,
}

public sealed record SearchStats(long Impressions, long Clicks, double Position);

public sealed record KeywordCandidate(
    string Text,
    KeywordMetrics Metrics,
    CandidateStatus Status,
    string? MergedInto,
    SearchStats? Search)
{
    public bool Selectable => Status is CandidateStatus.New or CandidateStatus.Merged or CandidateStatus.Strange;
}

public sealed record ImportPreview(
    IReadOnlyList<KeywordCandidate> Candidates,
    string? MetricsWarning,
    string? NextPageToken);

public sealed record ImportResult(int Added, int Skipped, IReadOnlyList<long> AddedIds);

public sealed record LsiCandidate(string Text, long? AvgMonthlySearches, bool AlreadySaved);
