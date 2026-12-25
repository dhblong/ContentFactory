using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Crawler.Application;
using ContentFactory.Keywords.Application;
using ContentFactory.SeoAudit.Application;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>
/// The crawler page. Pages arrive on background threads into a queue and reach the table in batches
/// (<see cref="FlushPending"/>, every 250 ms while running), so a fast crawl never floods the UI thread.
/// Each HTML page is scored by the SEO module while it is crawled; a finished crawl is saved with its scores
/// and compared with the website's previous completed crawl.
/// </summary>
public sealed partial class CrawlerViewModel : ObservableObject
{
    private const int BaseFilterCount = 8;

    private readonly ICrawler crawler;
    private readonly IPageFetcher fetcher;
    private readonly ISeoAuditor auditor;
    private readonly CrawlArchive archive;
    private readonly ICampaignService campaigns;
    private readonly IKeywordService keywordBank;
    private readonly IDialogService dialogs;
    private readonly TimeProvider time;

    public CrawlerViewModel(
        ICrawler crawler,
        IPageFetcher fetcher,
        ISeoAuditor auditor,
        CrawlArchive archive,
        ICampaignService campaigns,
        IKeywordService keywordBank,
        IDialogService dialogs,
        TimeProvider time)
    {
        this.crawler = crawler;
        this.fetcher = fetcher;
        this.auditor = auditor;
        this.archive = archive;
        this.campaigns = campaigns;
        this.keywordBank = keywordBank;
        this.dialogs = dialogs;
        this.time = time;
        Filters =
        [
            new(null, "Tất cả"),
            new(PageIssue.Error, "Lỗi 4xx/5xx"),
            new(PageIssue.Redirect, "Chuyển hướng"),
            new(PageIssue.MissingTitle, "Thiếu title"),
            new(PageIssue.DuplicateTitle, "Title trùng"),
            new(PageIssue.MissingMeta, "Thiếu meta description"),
            new(PageIssue.MissingH1, "Thiếu H1"),
            new(PageIssue.Noindex, "Noindex"),
        ];
        _comparisonFilters =
        [
            new("Trang mới", r => r.Change == RowChange.New),
            new("Trang biến mất", _ => true, goneRows: true),
            new("Đã cải thiện", r => r.Change == RowChange.Improved),
            new("Kém đi", r => r.Change == RowChange.Worse),
        ];
        SelectedFilter = Filters[0];
    }

    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentQueue<CrawledPage> _pending = new();
    private readonly ConcurrentDictionary<string, SeoReport> _reports = new(StringComparer.Ordinal);
    private readonly CrawlResults _results = new();
    private readonly List<CrawledRowViewModel> _rows = [];
    private readonly HashSet<string> _found = new(StringComparer.Ordinal);
    private readonly Stopwatch _clock = new();
    private readonly CrawlFilter[] _comparisonFilters;
    private IReadOnlyList<CrawledRowViewModel> _selectedRows = [];
    private CancellationTokenSource? _stop;
    private CrawlControl? _control;
    private DispatcherTimer? _timer;
    private string _host = string.Empty;

    // The run on screen once saved or opened (null = not in the history), and whether it is stored.
    private CrawlRunInfo? _shownRun;
    private bool _resultsSaved;

    // The previous run the shown one is compared with.
    private readonly CrawlResults _previousResults = new();
    private readonly List<CrawledRowViewModel> _goneRows = [];
    private IReadOnlyDictionary<string, SeoReport> _previousReports = new Dictionary<string, SeoReport>();
    private bool _scoresComparable;

    public ObservableCollection<CrawlFilter> Filters { get; }

    public RowCollection VisibleRows { get; } = [];

    /// <summary>Opens a campaign on the campaigns page; set by the main window.</summary>
    public Func<Guid, Task>? CampaignOpener { get; set; }

    [ObservableProperty]
    public partial string StartUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int MaxPages { get; set; } = 500;

    [ObservableProperty]
    public partial int MaxDepth { get; set; } = 5;

    [ObservableProperty]
    public partial int Threads { get; set; } = 2;

    [ObservableProperty]
    public partial int DelayMs { get; set; } = 500;

    [ObservableProperty]
    public partial bool RespectRobots { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(PauseCommand), nameof(ResumeCommand), nameof(StopCommand))]
    [NotifyCanExecuteChangedFor(nameof(OpenRunCommand), nameof(DeleteRunCommand), nameof(RescoreCommand))]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PauseCommand), nameof(ResumeCommand))]
    public partial bool IsPaused { get; private set; }

    /// <summary>A save, load, delete or rescore is in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEditSettings))]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(OpenRunCommand), nameof(DeleteRunCommand), nameof(RescoreCommand))]
    public partial bool IsBusy { get; private set; }

    public bool CanEditSettings => !IsRunning && !IsBusy;

    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>What happened to the results in the history, e.g. "Đã lưu vào lịch sử.".</summary>
    [ObservableProperty]
    public partial string SaveStatus { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial int CrawledCount { get; private set; }

    [ObservableProperty]
    public partial int FoundCount { get; private set; }

    [ObservableProperty]
    public partial double PagesPerSecond { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoRowsInFilter))]
    public partial bool HasResults { get; private set; }

    /// <summary>The last finished action, e.g. an export; shown as a toast.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>The database is connected: campaigns can be created and crawls are saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCampaignCommand), nameof(RescoreCommand))]
    public partial bool CanUseDatabase { get; set; }

    [ObservableProperty]
    public partial CrawlFilter SelectedFilter { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RescoreCommand))]
    public partial CrawledRowViewModel? SelectedRow { get; set; }

    public bool HasNoRowsInFilter => HasResults && VisibleRows.Count == 0;

    /// <summary>The shown run is the website's newest saved run; only that one can be rescored.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RescoreCommand))]
    public partial bool IsLatestRun { get; private set; }

    [ObservableProperty]
    public partial bool ShowHistory { get; set; }

    public ObservableCollection<CrawlHistoryItem> HistoryItems { get; } = [];

    [ObservableProperty]
    public partial string HistoryTitle { get; private set; } = "Lịch sử crawl";

    [ObservableProperty]
    public partial string HistoryMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComparing), nameof(ComparedRunText))]
    public partial CrawlRunInfo? ComparedRun { get; private set; }

    public bool IsComparing => ComparedRun is not null;

    public string ComparedRunText => ComparedRun is { } run
        ? $"So với lần crawl {run.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}"
        : string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<ComparisonMetric> ComparisonMetrics { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<string> ComparisonWarnings { get; private set; } = [];

    partial void OnSelectedFilterChanged(CrawlFilter value) => SyncVisibleRows(incremental: false);

    partial void OnSelectedRowChanged(CrawledRowViewModel? value) => value?.RefreshOutLinks();

    partial void OnShowHistoryChanged(bool value)
    {
        if (value)
        {
            _ = LoadHistoryCommand.ExecuteAsync(null);
        }
    }

    /// <summary>Called by the view when the table selection changes.</summary>
    public void SetSelectedRows(IReadOnlyList<CrawledRowViewModel> rows)
    {
        _selectedRows = rows;
        CreateCampaignCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Receives a crawled page; safe to call from any thread.</summary>
    public void Enqueue(CrawledPage page) => _pending.Enqueue(page);

    /// <summary>Moves the pages received so far into the table, counts and filters.</summary>
    public void FlushPending()
    {
        var batch = new List<CrawledPage>();
        while (_pending.TryDequeue(out var page))
        {
            batch.Add(page);
        }

        if (batch.Count == 0)
        {
            return;
        }

        _results.AddRange(batch);
        foreach (var page in batch)
        {
            _rows.Add(new CrawledRowViewModel(page, _results) { Report = _reports.GetValueOrDefault(page.Url.AbsoluteUri) });
            _found.Add(page.Url.AbsoluteUri);
            _found.UnionWith(page.InternalLinks.Select(l => l.AbsoluteUri));
        }

        foreach (var row in _rows)
        {
            row.Refresh();
        }

        SelectedRow?.RefreshOutLinks();

        CrawledCount = _results.Pages.Count;
        FoundCount = _found.Count;
        PagesPerSecond = _clock.Elapsed.TotalSeconds > 0 ? Math.Round(CrawledCount / _clock.Elapsed.TotalSeconds, 1) : 0;
        HasResults = true;
        UpdateFilterCounts();
        SyncVisibleRows(incremental: true);
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task StartAsync()
    {
        if (ParseStartUrl() is not { } start)
        {
            dialogs.ShowError("URL không hợp lệ. Hãy nhập địa chỉ website, ví dụ https://example.com");
            return;
        }

        var options = new CrawlOptions(MaxPages, MaxDepth, Threads, DelayMs, RespectRobots);
        if (options.Validate() is { IsFailure: true } invalid)
        {
            dialogs.ShowError(invalid.Error.Message);
            return;
        }

        if (HasResults && !dialogs.Confirm("Bắt đầu lần crawl mới sẽ xóa kết quả hiện tại. Tiếp tục?"))
        {
            return;
        }

        Reset();
        _host = start.Host;
        var keywords = await LoadKeywordsAsync(start);
        var lsi = await LoadLsiAsync();
        using var stop = new CancellationTokenSource();
        _stop = stop;
        _control = new CrawlControl();
        IsRunning = true;
        StatusText = "Đang chạy";
        SaveStatus = string.Empty;
        var startedAt = time.GetUtcNow();
        var status = CrawlRunStatus.Completed;
        string? error = null;
        _clock.Restart();
        StartTimer();
        try
        {
            var result = await crawler.RunAsync(start, options, Enqueue, _control, stop.Token, (page, html) => Score(page, html, keywords, lsi));
            (status, error, StatusText) =
                result.IsFailure ? (CrawlRunStatus.Failed, (string?)result.Error.Message, $"Lỗi: {result.Error.Message}")
                : stop.IsCancellationRequested ? (CrawlRunStatus.Stopped, null, "Đã dừng")
                : (CrawlRunStatus.Completed, null, "Hoàn tất");
        }
        catch (Exception ex)
        {
            // A bug must not leave the page saying "Đang chạy"; the rows found so far stay.
            (status, error, StatusText) = (CrawlRunStatus.Failed, ex.Message, $"Lỗi: {ex.Message}");
        }
        finally
        {
            _timer?.Stop();
            _clock.Stop();
            FlushPending();
            _stop = null;
            IsPaused = false;
            IsRunning = false;
        }

        var run = new CrawlRunInfo(
            Guid.NewGuid(), CrawlKeys.Host(start), start, options, status, error, startedAt, time.GetUtcNow(), CrawlRunStats.From(_results));
        await SaveAndCompareAsync(run);
    }

    private bool CanStart() => !IsRunning && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause()
    {
        _control?.Pause();
        IsPaused = true;
        StatusText = "Tạm dừng";
    }

    private bool CanPause() => IsRunning && !IsPaused;

    [RelayCommand(CanExecute = nameof(CanResume))]
    private void Resume()
    {
        _control?.Resume();
        IsPaused = false;
        StatusText = "Đang chạy";
    }

    private bool CanResume() => IsRunning && IsPaused;

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop() => _stop?.Cancel();

    [RelayCommand(CanExecute = nameof(HasResults))]
    private async Task ExportCsvAsync()
    {
        if (dialogs.PickSaveCsvFile($"crawl-{_host}-{DateTime.Now:yyyyMMdd-HHmm}.csv") is not { } path)
        {
            return;
        }

        var pages = VisibleRows.Select(r => r.Page).ToList();
        var scores = VisibleRows.ToDictionary(r => r.Url, r => r.Score, StringComparer.Ordinal);
        try
        {
            await using var file = File.Create(path);
            await CrawlCsv.WriteAsync(
                file, pages, _results, CancellationToken.None,
                [new CsvColumn("Điểm SEO", p => scores.GetValueOrDefault(p.Url.AbsoluteUri)?.ToString(CultureInfo.InvariantCulture))]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError($"Không lưu được tệp: {ex.Message}");
            return;
        }

        ShowNotice($"Đã xuất {pages.Count:N0} trang ra tệp CSV.");
    }

    [RelayCommand(CanExecute = nameof(CanCreateCampaign))]
    private async Task CreateCampaignAsync()
    {
        var titles = SelectedTitles();
        var created = await campaigns.CreateAsync(
            new CampaignDetailsInput($"Crawl {_host} {DateTime.Now:dd/MM/yyyy}", null, CampaignContentType.Seo, "vi", null, 1),
            CancellationToken.None);
        if (created.IsFailure)
        {
            dialogs.ShowError(created.Error.Message);
            return;
        }

        var added = await campaigns.AddTopicsAsync(created.Value.Id, created.Value.Version, string.Join('\n', titles), CancellationToken.None);
        if (added.IsFailure)
        {
            // The campaign exists without topics; open it anyway so the user can add them by hand.
            dialogs.ShowError(added.Error.Message);
        }

        if (CampaignOpener is { } open)
        {
            await open(created.Value.Id);
        }
    }

    private bool CanCreateCampaign() => CanUseDatabase && SelectedTitles().Count > 0;

    [RelayCommand]
    private async Task LoadHistoryAsync()
    {
        if (!CanUseDatabase)
        {
            HistoryItems.Clear();
            HistoryMessage = "Chưa kết nối cơ sở dữ liệu nên chưa có lịch sử.";
            return;
        }

        if (ParseStartUrl() is not { } start)
        {
            HistoryItems.Clear();
            HistoryMessage = "Nhập URL website để xem lịch sử crawl.";
            return;
        }

        try
        {
            ShowHistoryOf(CrawlKeys.Host(start), await archive.ListAsync(CrawlKeys.Host(start), CancellationToken.None));
        }
        catch (Exception ex)
        {
            HistoryMessage = $"Không tải được lịch sử: {ex.Message}";
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseHistory))]
    private async Task OpenRunAsync(CrawlHistoryItem? item)
    {
        if (item is null
            || (HasResults && !_resultsSaved && !dialogs.Confirm("Kết quả hiện tại chưa được lưu sẽ bị thay thế. Tiếp tục?")))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var (pages, reports) = await archive.LoadAsync(item.Run.Id, CancellationToken.None);
            var history = await archive.ListAsync(item.Run.Host, CancellationToken.None);
            Reset();
            _host = item.Run.StartUrl.Host;
            StartUrl = item.Run.StartUrl.AbsoluteUri;
            foreach (var (url, report) in reports)
            {
                _reports[url] = report;
            }

            pages.ToList().ForEach(Enqueue);
            FlushPending();
            PagesPerSecond = 0;
            StatusText = $"Lần crawl {item.Title} · {CrawlHistoryItem.StatusName(item.Run.Status)}";
            SaveStatus = "Đang xem kết quả đã lưu.";
            _shownRun = item.Run;
            _resultsSaved = true;
            ShowHistoryOf(item.Run.Host, history);
            await CompareWithPreviousAsync(item.Run, history);
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không mở được lần crawl: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseHistory))]
    private async Task DeleteRunAsync(CrawlHistoryItem? item)
    {
        if (item is null || !dialogs.Confirm($"Xóa lần crawl {item.Title} ({item.Detail})? Không hoàn tác được."))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await archive.DeleteAsync(item.Run.Id, CancellationToken.None);
            if (_shownRun?.Id == item.Run.Id)
            {
                // The rows stay on screen but are no longer in the history.
                _shownRun = null;
                _resultsSaved = false;
                SaveStatus = "Lần crawl này đã bị xóa khỏi lịch sử.";
            }

            ShowHistoryOf(item.Run.Host, await archive.ListAsync(item.Run.Host, CancellationToken.None));
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không xóa được lần crawl: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanUseHistory(CrawlHistoryItem? item) => item is not null && !IsRunning && !IsBusy;

    /// <summary>Fetches the selected page again and scores it with the keyword in its box, which is kept for the next crawls.</summary>
    [RelayCommand(CanExecute = nameof(CanRescore))]
    private async Task RescoreAsync()
    {
        if (SelectedRow is not { } row || _shownRun is not { } run)
        {
            return;
        }

        var keyword = row.KeywordInput.Trim() is { Length: > 0 } typed ? typed[..Math.Min(typed.Length, SeoReport.KeywordMaxLength)] : null;
        IsBusy = true;
        try
        {
            var fetched = await fetcher.FetchAsync(row.Page.Url, CancellationToken.None);
            if (fetched.Error is { } fetchError || fetched.StatusCode != 200 || fetched.Body is null)
            {
                dialogs.ShowError($"Không tải lại được trang: {fetched.Error ?? $"mã {fetched.StatusCode}"}");
                return;
            }

            await archive.SetKeywordAsync(row.Page.Url, keyword, CancellationToken.None);
            var lsi = await LoadLsiAsync();
            var report = auditor.Audit(row.Page.Url, fetched.Body, keyword, lsi.For(keyword));
            await archive.ReplaceAuditAsync(run.Id, row.Page.Url, report, CancellationToken.None);
            _reports[row.Page.Url.AbsoluteUri] = report;
            row.Report = report;
            if (IsComparing)
            {
                UpdateFilterCounts();
                ComparisonMetrics = BuildMetrics(ComparedRun!);
            }

            ShowNotice($"Đã chấm lại: {report.Score} điểm.");
        }
        catch (Exception ex)
        {
            dialogs.ShowError($"Không chấm lại được: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRescore() =>
        SelectedRow is { Page.IsHtmlOk: true, Change: not RowChange.Gone } && IsLatestRun && CanUseDatabase && !IsRunning && !IsBusy;

    private void Score(CrawledPage page, string html, IReadOnlyDictionary<string, string> keywords, LsiLookup lsi)
    {
        var keyword = keywords.GetValueOrDefault(CrawlKeys.UrlHash(page.Url));
        _reports[page.Url.AbsoluteUri] = auditor.Audit(page.Url, html, keyword, lsi.For(keyword));
    }

    /// <summary>LSI from the keyword bank for the LSI-coverage check; without it that check is simply not applicable.</summary>
    private async Task<LsiLookup> LoadLsiAsync()
    {
        if (!CanUseDatabase)
        {
            return LsiLookup.Empty;
        }

        try
        {
            return await keywordBank.LoadLsiLookupAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            return LsiLookup.Empty;
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> LoadKeywordsAsync(Uri start)
    {
        if (!CanUseDatabase)
        {
            return new Dictionary<string, string>();
        }

        try
        {
            return await archive.LoadKeywordsAsync(CrawlKeys.Host(start), CancellationToken.None);
        }
        catch (Exception)
        {
            // Without the stored keywords pages are scored with a guessed keyword; the crawl itself still runs.
            return new Dictionary<string, string>();
        }
    }

    private async Task SaveAndCompareAsync(CrawlRunInfo run)
    {
        if (!CanUseDatabase)
        {
            SaveStatus = "Chưa kết nối cơ sở dữ liệu — kết quả sẽ không được lưu.";
            return;
        }

        if (_results.Pages.Count == 0)
        {
            return;
        }

        IsBusy = true;
        SaveStatus = "Đang lưu vào lịch sử…";
        try
        {
            await archive.SaveAsync(run, _results, new Dictionary<string, SeoReport>(_reports, StringComparer.Ordinal), CancellationToken.None);
            _shownRun = run;
            _resultsSaved = true;
            SaveStatus = "Đã lưu vào lịch sử.";
        }
        catch (Exception ex)
        {
            SaveStatus = $"Không lưu được: {ex.Message}";
        }

        try
        {
            var history = await archive.ListAsync(run.Host, CancellationToken.None);
            ShowHistoryOf(run.Host, history);
            await CompareWithPreviousAsync(run, history);
        }
        catch (Exception ex)
        {
            HistoryMessage = $"Không tải được lịch sử: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowHistoryOf(string host, IReadOnlyList<SavedRun> runs)
    {
        HistoryTitle = $"Lịch sử crawl của {host}";
        HistoryItems.Clear();
        for (var i = 0; i < runs.Count; i++)
        {
            HistoryItems.Add(new CrawlHistoryItem(runs[i], isNewest: i == 0, isShown: runs[i].Run.Id == _shownRun?.Id));
        }

        HistoryMessage = runs.Count == 0 ? "Chưa có lần crawl nào được lưu cho website này." : string.Empty;
        IsLatestRun = _shownRun is { } shown && runs.Count > 0 && runs[0].Run.Id == shown.Id;
    }

    /// <summary>Compares <paramref name="run"/> with the newest completed run of the same website that started before it.</summary>
    private async Task CompareWithPreviousAsync(CrawlRunInfo run, IReadOnlyList<SavedRun> history)
    {
        var previous = history
            .Select(h => h.Run)
            .Where(r => r.Id != run.Id && r.Status == CrawlRunStatus.Completed && r.StartedAt < run.StartedAt)
            .MaxBy(r => r.StartedAt);
        if (previous is null)
        {
            return;
        }

        var (pages, reports) = await archive.LoadAsync(previous.Id, CancellationToken.None);
        _previousResults.AddRange(pages);
        var current = _reports.Values.Select(r => r.RulesVersion).Distinct().ToList();
        var before = reports.Values.Select(r => r.RulesVersion).Distinct().ToList();
        _scoresComparable = current.Count == 1 && before.Count == 1 && current[0] == before[0];

        foreach (var row in _rows)
        {
            var old = _previousResults.Find(row.Page.Url);
            row.SetComparison(
                old is not null,
                IssueCount(_results.IssuesOf(row.Page)),
                old is null ? 0 : IssueCount(_previousResults.IssuesOf(old)),
                reports.GetValueOrDefault(row.Page.Url.AbsoluteUri),
                _scoresComparable);
        }

        foreach (var page in _previousResults.Pages.Where(p => _results.Find(p.Url) is null))
        {
            var gone = new CrawledRowViewModel(page, _previousResults) { Report = reports.GetValueOrDefault(page.Url.AbsoluteUri) };
            gone.MarkGone();
            _goneRows.Add(gone);
        }

        List<string> warnings = [];
        if (previous.StartUrl != run.StartUrl || previous.Options with { Threads = 0, DelayMs = 0 } != run.Options with { Threads = 0, DelayMs = 0 })
        {
            warnings.Add("Thiết lập khác lần trước (URL bắt đầu, số trang, độ sâu hoặc robots.txt) nên số liệu có thể không so được.");
        }

        if (run.Status != CrawlRunStatus.Completed)
        {
            warnings.Add("Lần crawl này chưa chạy hết nên một số trang có thể bị tính là biến mất.");
        }

        if (current.Count > 0 && before.Count > 0 && !_scoresComparable)
        {
            warnings.Add("Bộ tiêu chí SEO đã thay đổi nên không so điểm SEO với lần trước.");
        }

        ComparisonWarnings = warnings;
        ComparedRun = previous;
        _previousReports = reports;
        ComparisonMetrics = BuildMetrics(previous);
        foreach (var filter in _comparisonFilters)
        {
            Filters.Add(filter);
        }

        UpdateFilterCounts();
    }

    private List<ComparisonMetric> BuildMetrics(CrawlRunInfo previous)
    {
        var (old, now) = (previous.Stats, CrawlRunStats.From(_results));
        List<ComparisonMetric> metrics =
        [
            new("Số trang", old.Pages, now.Pages, null),
            new("Lỗi 4xx/5xx", old.Errors, now.Errors, true),
            new("Chuyển hướng", old.Redirects, now.Redirects, true),
            new("Thiếu title", old.MissingTitle, now.MissingTitle, true),
            new("Title trùng", old.DuplicateTitle, now.DuplicateTitle, true),
            new("Thiếu meta description", old.MissingMeta, now.MissingMeta, true),
            new("Thiếu H1", old.MissingH1, now.MissingH1, true),
            new("Noindex", old.Noindex, now.Noindex, true),
            new("Thời gian phản hồi TB (ms)", old.AvgResponseMs, now.AvgResponseMs, true),
        ];
        if (_scoresComparable)
        {
            metrics.Add(new("Điểm SEO trung bình", Average(_previousReports.Values), Average(_reports.Values), false));
        }

        return metrics;
    }

    private static int Average(IEnumerable<SeoReport> reports) =>
        SeoSummary.From([.. reports.Select(r => (r.Score, r.RulesVersion))]).AvgScore;

    private static int IssueCount(PageIssue issues) => BitOperations.PopCount((uint)issues);

    private List<string> SelectedTitles() =>
        [.. _selectedRows.Select(r => r.Title?.Trim()).OfType<string>().Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    private Uri? ParseStartUrl()
    {
        var text = StartUrl.Trim();
        if (text.Length > 0 && !text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            && url.Host.Length > 0
            ? url
            : null;
    }

    private void ShowNotice(string text)
    {
        Notice = null;
        Notice = text;
    }

    private void Reset()
    {
        _pending.Clear();
        _reports.Clear();
        _results.Clear();
        _rows.Clear();
        _found.Clear();
        _shownRun = null;
        _resultsSaved = false;
        IsLatestRun = false;
        ClearComparison();
        VisibleRows.Clear();
        SetSelectedRows([]);
        SelectedRow = null;
        CrawledCount = 0;
        FoundCount = 0;
        PagesPerSecond = 0;
        HasResults = false;
        UpdateFilterCounts();
        ExportCsvCommand.NotifyCanExecuteChanged();
        foreach (var item in HistoryItems)
        {
            item.IsShown = false;
        }
    }

    private void ClearComparison()
    {
        _previousResults.Clear();
        _previousReports = new Dictionary<string, SeoReport>();
        _goneRows.Clear();
        _scoresComparable = false;
        ComparedRun = null;
        ComparisonMetrics = [];
        ComparisonWarnings = [];
        if (SelectedFilter?.IsComparison == true)
        {
            SelectedFilter = Filters[0];
        }

        while (Filters.Count > BaseFilterCount)
        {
            Filters.RemoveAt(Filters.Count - 1);
        }
    }

    private void StartTimer()
    {
        _timer ??= new DispatcherTimer(FlushInterval, DispatcherPriority.Background, (_, _) => FlushPending(), Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    private void UpdateFilterCounts()
    {
        foreach (var filter in Filters)
        {
            filter.Count =
                filter.ShowsGoneRows ? _goneRows.Count
                : filter.IsComparison ? _rows.Count(r => filter.Matches(_results, r))
                : filter.Issue is { } issue ? _results.Count(issue)
                : _results.Pages.Count;
        }
    }

    // A new tab replaces the rows in one change (fast with thousands of rows); a batch during the crawl
    // patches the visible rows in crawl order, so the table keeps its scroll and selection.
    private void SyncVisibleRows(bool incremental)
    {
        var filter = SelectedFilter ?? Filters[0];
        var wanted = (filter.ShowsGoneRows ? _goneRows : _rows).Where(r => filter.Matches(_results, r)).ToList();
        if (!incremental)
        {
            VisibleRows.ReplaceAll(wanted);
            OnPropertyChanged(nameof(HasNoRowsInFilter));
            return;
        }

        var wantedSet = wanted.ToHashSet();
        for (var i = VisibleRows.Count - 1; i >= 0; i--)
        {
            if (!wantedSet.Contains(VisibleRows[i]))
            {
                VisibleRows.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i >= VisibleRows.Count)
            {
                VisibleRows.Add(wanted[i]);
            }
            else if (!ReferenceEquals(VisibleRows[i], wanted[i]))
            {
                VisibleRows.Insert(i, wanted[i]);
            }
        }

        OnPropertyChanged(nameof(HasNoRowsInFilter));
    }
}
