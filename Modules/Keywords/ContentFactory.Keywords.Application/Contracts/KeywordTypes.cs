namespace ContentFactory.Keywords.Application.Contracts;

public enum KeywordSource
{
    Manual,
    GoogleAds,
    SearchConsole,
}

public enum LsiSource
{
    Ai,
    Manual,
}

public enum Competition
{
    Low,
    Medium,
    High,
}

public sealed record KeywordMetrics(
    long? AvgMonthlySearches,
    Competition? Competition,
    int? CompetitionIndex,
    long? LowBidMicros,
    long? HighBidMicros)
{
    public static KeywordMetrics Empty { get; } = new(null, null, null, null, null);
}

/// <summary>Đã tra xong <see cref="Done"/> trên <see cref="Total"/> lô lượng tìm kiếm.</summary>
public sealed record LookupProgress(int Done, int Total);

/// <summary>Đã cập nhật số liệu <see cref="Done"/> trên <see cref="Total"/> từ khóa.</summary>
public sealed record RefreshProgress(int Done, int Total);

/// <summary>Refreshed: số từ khóa đã gửi tra; Skipped: số từ còn mới nên bỏ qua.</summary>
public sealed record RefreshResult(int Refreshed, int Skipped);
