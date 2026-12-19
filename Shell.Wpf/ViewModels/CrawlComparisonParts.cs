using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Crawler.Application;
using ContentFactory.SeoAudit.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>How a page changed since the previous run; <see cref="None"/> while nothing is compared.</summary>
public enum RowChange
{
    None,
    Same,
    New,
    Improved,
    Worse,
    Gone,
}

public enum MetricTrend
{
    Neutral,
    Same,
    Better,
    Worse,
}

/// <summary>One website figure, previous run → this run, e.g. "Lỗi 4xx/5xx: 12 → 3 (−9)".</summary>
public sealed record ComparisonMetric(string Name, int Old, int New, bool? LowerIsBetter)
{
    public string Text => $"{Name}: {Old:N0} → {New:N0} ({Delta})";

    public MetricTrend Trend =>
        LowerIsBetter is not { } lower ? MetricTrend.Neutral
        : New == Old ? MetricTrend.Same
        : (New < Old) == lower ? MetricTrend.Better
        : MetricTrend.Worse;

    private string Delta => (New - Old) switch
    {
        > 0 and var d => $"+{d:N0}",
        < 0 and var d => $"−{-d:N0}",
        _ => "±0",
    };
}

/// <summary>One SEO rule outcome as the "Đánh giá SEO" tab lists it.</summary>
public sealed record SeoCheckLine(string Code, string Group, string Name, SeoCheckResult Result, string Detail, string ChangeText)
{
    public string Glyph => Result switch
    {
        SeoCheckResult.Pass => "✓",
        SeoCheckResult.Warn => "!",
        SeoCheckResult.Fail => "✗",
        _ => "–",
    };
}

/// <summary>A saved run in the history panel.</summary>
public sealed partial class CrawlHistoryItem(SavedRun saved, bool isNewest, bool isShown) : ObservableObject
{
    public CrawlRunInfo Run { get; } = saved.Run;

    public SeoSummary? Seo { get; } = saved.Seo;

    public bool IsNewest { get; } = isNewest;

    [ObservableProperty]
    public partial bool IsShown { get; set; } = isShown;

    public string Title => Run.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public string Detail => $"{Run.Stats.Pages:N0} trang · {StatusName(Run.Status)}";

    public string ScoreText => Seo is { } s && s.Good + s.Ok + s.Bad > 0 ? $"Điểm SEO {s.AvgScore}" : string.Empty;

    public SeoReportBand? ScoreBand => Seo is { } s && s.Good + s.Ok + s.Bad > 0 ? SeoReport.BandOf(s.AvgScore) : null;

    public static string StatusName(CrawlRunStatus status) => status switch
    {
        CrawlRunStatus.Completed => "Hoàn tất",
        CrawlRunStatus.Stopped => "Đã dừng",
        _ => "Lỗi",
    };
}
