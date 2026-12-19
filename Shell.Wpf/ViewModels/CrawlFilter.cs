using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>A results tab: all pages, the pages with one issue, or a comparison group (new, gone, better, worse).</summary>
public sealed partial class CrawlFilter : ObservableObject
{
    private readonly Func<CrawlResults, CrawledRowViewModel, bool> _matches;

    public CrawlFilter(PageIssue? issue, string title)
    {
        Issue = issue;
        Title = title;
        _matches = (results, row) => issue is not { } i || results.IssuesOf(row.Page).HasFlag(i);
    }

    /// <summary>A comparison tab; <paramref name="goneRows"/> = it lists the pages of the previous run that are no longer found.</summary>
    public CrawlFilter(string title, Func<CrawledRowViewModel, bool> matches, bool goneRows = false)
    {
        Title = title;
        IsComparison = true;
        ShowsGoneRows = goneRows;
        _matches = (_, row) => matches(row);
    }

    public PageIssue? Issue { get; }

    public string Title { get; }

    public bool IsComparison { get; }

    public bool ShowsGoneRows { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial int Count { get; set; }

    public string Label => $"{Title} ({Count:N0})";

    public bool Matches(CrawlResults results, CrawledRowViewModel row) => _matches(results, row);
}
