using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Crawler.Application;
using ContentFactory.SeoAudit.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

public enum RowStatusKind
{
    Ok,
    Redirect,
    Error,
}

/// <summary>One crawled page as the results table and the detail pane show it, with its SEO score and how it changed.</summary>
public sealed partial class CrawledRowViewModel(CrawledPage page, CrawlResults results) : ObservableObject
{
    private int _shownInlinks;
    private int _shownCrawledOutLinks;

    // Comparison with the previous run; meaningful only while _comparing.
    private bool _comparing;
    private bool _gone;
    private bool _existedBefore;
    private int _issuesNow;
    private int _issuesBefore;
    private SeoReport? _previousReport;
    private bool _scoresComparable;

    public CrawledPage Page { get; } = page;

    public string Url => Page.Url.AbsoluteUri;

    public string StatusText => CrawlCsv.StatusText(Page);

    public RowStatusKind StatusKind => Page.StatusCode switch
    {
        null or >= 400 => RowStatusKind.Error,
        >= 300 => RowStatusKind.Redirect,
        _ => RowStatusKind.Ok,
    };

    public int ResponseMs => Page.ResponseMs;

    public string? ContentType => Page.ContentType;

    public int Depth => Page.Depth;

    public string? Title => Page.Title;

    public int TitleLength => Page.Title?.Length ?? 0;

    public string? MetaDescription => Page.MetaDescription;

    public int MetaLength => Page.MetaDescription?.Length ?? 0;

    public string? FirstH1 => Page.Headings.FirstOrDefault(h => h.Level == 1)?.Text;

    public int H1Count => Page.Headings.Count(h => h.Level == 1);

    public int WordCount => Page.WordCount;

    public string? Canonical => Page.Canonical;

    public string NoindexText => Page.Noindex ? "Có" : "Không";

    public string? RedirectTo => Page.RedirectTo?.AbsoluteUri;

    /// <summary>Grows as later pages link here; refreshed after each batch.</summary>
    public int Inlinks => results.InlinksOf(Page.Url).Count;

    public IReadOnlyList<string> HeadingLines => [.. Page.Headings.Select(h => $"H{h.Level} · {h.Text}")];

    public IReadOnlyList<string> OutLinkLines =>
        [.. Page.InternalLinks.Select(l => $"{l.AbsoluteUri} · {(results.Find(l) is { } target ? CrawlCsv.StatusText(target) : "chưa crawl")}")];

    public IReadOnlyList<string> InlinkSources => [.. results.InlinksOf(Page.Url).Select(u => u.AbsoluteUri)];

    /// <summary>The page's SEO score; null for pages that are not working HTML.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Score), nameof(ScoreBand), nameof(KeywordNote), nameof(CheckLines), nameof(Change), nameof(ScoreDeltaText))]
    public partial SeoReport? Report { get; set; }

    /// <summary>The keyword box of the "Đánh giá SEO" tab; starts as the keyword the page was scored with.</summary>
    [ObservableProperty]
    public partial string KeywordInput { get; set; } = string.Empty;

    partial void OnReportChanged(SeoReport? value) => KeywordInput = value?.Keyword ?? string.Empty;

    public int? Score => Report?.Score;

    public SeoReportBand? ScoreBand => Report?.Band;

    public string KeywordNote =>
        Report is null ? "Chỉ chấm điểm trang HTML hoạt động (mã 200)."
        : Report.KeywordIsGuess ? "Từ khóa tạm lấy từ H1/title. Sửa rồi bấm \"Chấm lại\" để lưu cho trang này."
        : string.Empty;

    public RowChange Change =>
        !_comparing ? RowChange.None
        : _gone ? RowChange.Gone
        : !_existedBefore ? RowChange.New
        : ScoreDelta is { } delta && delta != 0 ? (delta > 0 ? RowChange.Improved : RowChange.Worse)
        : _issuesNow != _issuesBefore ? (_issuesNow < _issuesBefore ? RowChange.Improved : RowChange.Worse)
        : RowChange.Same;

    /// <summary>Score now minus score in the previous run, when both exist and use the same rules.</summary>
    public int? ScoreDelta =>
        _comparing && !_gone && _existedBefore && _scoresComparable && Report is { } now && _previousReport is { } before ? now.Score - before.Score : null;

    public string ScoreDeltaText => Change switch
    {
        RowChange.New => "Mới",
        RowChange.Gone => "Biến mất",
        RowChange.None => string.Empty,
        _ => ScoreDelta switch
        {
            > 0 and var d => $"▲ {d}",
            < 0 and var d => $"▼ {-d}",
            0 => "=",
            _ => string.Empty,
        },
    };

    public IReadOnlyList<SeoCheckLine> CheckLines =>
        Report is null ? [] : [.. Report.Checks.Select(c => new SeoCheckLine(c.Code, c.Group, c.Name, c.Result, c.Detail, ChangeOf(c)))];

    /// <summary>Re-reads the inlink values when later pages linked here; cheap enough for every row on every batch.</summary>
    public void Refresh()
    {
        var inlinks = Inlinks;
        if (inlinks != _shownInlinks)
        {
            _shownInlinks = inlinks;
            OnPropertyChanged(nameof(Inlinks));
            OnPropertyChanged(nameof(InlinkSources));
        }
    }

    /// <summary>Re-reads the out-link statuses when more of the linked pages were crawled; done for the selected row only.</summary>
    public void RefreshOutLinks()
    {
        var crawled = Page.InternalLinks.Count(l => results.Find(l) is not null);
        if (crawled != _shownCrawledOutLinks)
        {
            _shownCrawledOutLinks = crawled;
            OnPropertyChanged(nameof(OutLinkLines));
        }
    }

    /// <summary>Compares this page with the same URL in the previous run (<paramref name="existedBefore"/> false = a new page).</summary>
    public void SetComparison(bool existedBefore, int issuesNow, int issuesBefore, SeoReport? previousReport, bool scoresComparable)
    {
        (_comparing, _gone, _existedBefore, _issuesNow, _issuesBefore, _previousReport, _scoresComparable) =
            (true, false, existedBefore, issuesNow, issuesBefore, previousReport, scoresComparable);
        RaiseComparison();
    }

    /// <summary>Marks a page of the previous run that this run no longer found.</summary>
    public void MarkGone()
    {
        (_comparing, _gone) = (true, true);
        RaiseComparison();
    }

    public void ClearComparison()
    {
        if (!_comparing)
        {
            return;
        }

        (_comparing, _gone, _previousReport) = (false, false, null);
        RaiseComparison();
    }

    private string ChangeOf(SeoCheck check)
    {
        if (ScoreDelta is null || _previousReport?.Checks.FirstOrDefault(c => c.Code == check.Code) is not { } before || before.Result == check.Result)
        {
            return string.Empty;
        }

        return check.Result == SeoCheckResult.Pass && before.Result is SeoCheckResult.Warn or SeoCheckResult.Fail ? "mới đạt"
            : before.Result == SeoCheckResult.Pass && check.Result is SeoCheckResult.Warn or SeoCheckResult.Fail ? "mới lỗi"
            : string.Empty;
    }

    private void RaiseComparison()
    {
        OnPropertyChanged(nameof(Change));
        OnPropertyChanged(nameof(ScoreDelta));
        OnPropertyChanged(nameof(ScoreDeltaText));
        OnPropertyChanged(nameof(CheckLines));
    }
}
