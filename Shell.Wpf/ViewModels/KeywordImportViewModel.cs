using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>
/// Panel "Thêm từ khóa": 3 tab (Nhập tay, Google Ads, Search Console) đi chung 3 bước — nhập nguồn,
/// xem trước và tick, chọn nhóm rồi lưu. Ô nhập và bản xem trước của từng tab được giữ trong phiên.
/// </summary>
public sealed partial class KeywordImportViewModel : ObservableObject
{
    public const int ManualTab = 0;
    public const int GoogleAdsTab = 1;
    public const int SearchConsoleTab = 2;
    private const int MaxSeeds = 20;

    private readonly IKeywordService _service;
    private readonly IDialogService _dialogs;
    private readonly TabPreview[] _tabs = [new(), new(), new()];
    private bool _sitesLoaded;
    private bool _syncing;
    private bool _saving;
    private bool _filterErrorShown;
    private bool _changingRows;
    private readonly IProgress<LookupProgress> _lookupProgress;

    public KeywordImportViewModel(IKeywordService service, IDialogService dialogs)
    {
        _service = service;
        _dialogs = dialogs;
        // Báo ngay (không qua SynchronizationContext): dịch vụ chạy tiếp trên luồng giao diện sau mỗi await.
        _lookupProgress = new InlineProgress<LookupProgress>(p => ProgressText = $"Đang tra lượng tìm kiếm… lô {p.Done}/{p.Total}");
        UpdateManualCounter();
    }

    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    /// <summary>Lưu xong: trang Từ khóa tải lại và tô sáng các từ vừa thêm.</summary>
    public event EventHandler<ImportResult>? Imported;

    /// <summary>Mở Cài đặt ở tab đã cho; do trang Từ khóa gán.</summary>
    public Action<int>? SettingsOpener { get; set; }

    public ObservableCollection<KeywordCandidateViewModel> Candidates { get; } = [];

    public ObservableCollection<string> SiteOptions { get; } = [];

    public ObservableCollection<string> GroupSuggestions { get; } = [];

    public IReadOnlyList<KeyValuePair<SearchPeriod, string>> PeriodOptions { get; } =
    [
        new(SearchPeriod.Days28, "28 ngày"),
        new(SearchPeriod.Months3, "3 tháng"),
        new(SearchPeriod.Months12, "12 tháng"),
    ];

    /// <summary>Xong khi danh sách website Search Console đã tải.</summary>
    public Task SitesLoading { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualTab), nameof(IsGoogleAdsTab), nameof(IsSearchConsoleTab))]
    public partial int SelectedTab { get; set; }

    public bool IsManualTab => SelectedTab == ManualTab;

    public bool IsGoogleAdsTab => SelectedTab == GoogleAdsTab;

    public bool IsSearchConsoleTab => SelectedTab == SearchConsoleTab;

    [ObservableProperty]
    public partial string ManualText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ManualCounterText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSeedKeywords), nameof(IsSeedUrl), nameof(IsSeedSite))]
    public partial KeywordSeedKind SeedKind { get; set; }

    public bool IsSeedKeywords
    {
        get => SeedKind == KeywordSeedKind.Keywords;
        set { if (value) SeedKind = KeywordSeedKind.Keywords; }
    }

    public bool IsSeedUrl
    {
        get => SeedKind == KeywordSeedKind.Url;
        set { if (value) SeedKind = KeywordSeedKind.Url; }
    }

    public bool IsSeedSite
    {
        get => SeedKind == KeywordSeedKind.Site;
        set { if (value) SeedKind = KeywordSeedKind.Site; }
    }

    [ObservableProperty]
    public partial string SeedKeywords { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SeedUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SeedSite { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? SelectedSite { get; set; }

    [ObservableProperty]
    public partial SearchPeriod Period { get; set; } = SearchPeriod.Months3;

    [ObservableProperty]
    public partial long MinImpressions { get; set; } = 10;

    /// <summary>"Chỉ chọn từ ≥ N lượt/tháng"; nhớ trong phiên, mặc định 100.</summary>
    [ObservableProperty]
    public partial string ThresholdText { get; set; } = "100";

    /// <summary>Chủ đề để AI loại từ lạc đề; để trống thì chỉ loại từ rác.</summary>
    [ObservableProperty]
    public partial string Topic { get; set; } = string.Empty;

    public ObservableCollection<AiModelChoice> AiModels { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AiFilterCommand))]
    public partial AiModelChoice? SelectedAiModel { get; set; }

    /// <summary>Dòng gợi ý dưới ô Chủ đề, chỉ hiện khi ô đó đang hiện.</summary>
    public bool HasAiFilterHint => HasCandidates && HasAiModels;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAiFilterHint))]
    public partial bool HasAiModels { get; private set; }

    [ObservableProperty]
    public partial bool ShowAiSelector { get; private set; }

    [ObservableProperty]
    public partial string GroupName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(SaveCommand), nameof(LoadMoreCommand), nameof(AiFilterCommand))]
    [NotifyPropertyChangedFor(nameof(PreviewText))]
    public partial bool IsBusy { get; private set; }

    public string PreviewText => IsBusy ? "Đang lấy…" : "Xem trước";

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(AiFilterCommand))]
    [NotifyPropertyChangedFor(nameof(SaveText))]
    public partial int CheckedCount { get; private set; }

    public string SaveText => $"Thêm {CheckedCount} từ khóa";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAiFilterHint))]
    public partial bool HasCandidates { get; private set; }

    [ObservableProperty]
    public partial string CandidateSummary { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial string? NextPageToken { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsGoogleSettings))]
    public partial string? WarningText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsGoogleSettings))]
    public partial string? ErrorText { get; private set; }

    /// <summary>Báo thêm bằng toast. Khi lọc AI nhiều lô, số từ trong câu lỗi đổi liên tục nên chỉ báo lần đầu.</summary>
    partial void OnErrorTextChanged(string? value)
    {
        if (value is not null && !_filterErrorShown)
        {
            _filterErrorShown = ProgressText.Length > 0;
            _dialogs.ShowError(value);
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsGoogleSettings))]
    public partial bool IsGoogleError { get; private set; }

    /// <summary>Lỗi hoặc cảnh báo đến từ Google: hiện nút "Mở Cài đặt".</summary>
    public bool NeedsGoogleSettings => WarningText is not null || (ErrorText is not null && IsGoogleError);

    partial void OnManualTextChanged(string value) => UpdateManualCounter();

    partial void OnSelectedTabChanged(int oldValue, int newValue)
    {
        Store(oldValue);
        Restore(newValue);
        if (newValue == SearchConsoleTab && !_sitesLoaded)
        {
            SitesLoading = LoadSitesAsync();
        }
    }

    public async Task OpenAsync()
    {
        IsOpen = true;
        RefreshAiModels();
        if (SelectedTab == SearchConsoleTab && !_sitesLoaded)
        {
            SitesLoading = LoadSitesAsync();
        }

        try
        {
            var groups = await _service.ListGroupsAsync(CancellationToken.None);
            GroupSuggestions.Clear();
            foreach (var group in groups.OrderBy(g => g.Name, StringComparer.Create(KeywordRowViewModel.Vietnamese, true)))
            {
                GroupSuggestions.Add(group.Name);
            }
        }
        catch (Exception ex)
        {
            // Gợi ý nhóm chỉ để tiện gõ; vẫn gõ tên nhóm mới được.
            ErrorText = $"Không tải được danh sách nhóm: {ex.Message}";
        }
    }

    /// <summary>Đóng panel; hỏi trước khi bỏ bản xem trước chưa lưu. Trả về false khi người dùng không đồng ý.</summary>
    public bool RequestClose()
    {
        // Đang lưu: để việc lưu tự đóng panel, không hỏi "bản xem trước sẽ mất".
        if (_saving)
        {
            return false;
        }

        Store(SelectedTab);
        if (_tabs.Any(t => t.Candidates.Count > 0) && !_dialogs.Confirm("Đóng panel? Bản xem trước chưa lưu sẽ mất."))
        {
            return false;
        }

        PreviewCancelCommand.Execute(null);
        LoadMoreCancelCommand.Execute(null);
        AiFilterCancelCommand.Execute(null);
        foreach (var tab in _tabs)
        {
            tab.Clear();
        }

        Restore(SelectedTab);
        ClearMessages();
        IsOpen = false;
        return true;
    }

    [RelayCommand]
    private void Close() => RequestClose();

    /// <summary>Nút Hủy: dừng việc đang chạy (xem trước, tải thêm gợi ý hoặc lọc bằng AI).</summary>
    [RelayCommand]
    private void CancelBusy()
    {
        PreviewCancelCommand.Execute(null);
        LoadMoreCancelCommand.Execute(null);
        AiFilterCancelCommand.Execute(null);
    }

    /// <summary>Thêm từ khóa từ tệp .txt (mỗi dòng một từ) hoặc .csv (lấy cột đầu) vào ô nhập tay.</summary>
    public async Task ImportFileAsync(string path)
    {
        try
        {
            var text = await File.ReadAllTextAsync(path, Encoding.UTF8);
            var lines = string.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase)
                ? CsvFirstColumn(text)
                : text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            var added = string.Join("\n", lines.Where(l => !string.IsNullOrWhiteSpace(l)));
            ManualText = ManualText.Length == 0 ? added : ManualText.TrimEnd('\r', '\n') + "\n" + added;
            SelectedTab = ManualTab;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ErrorText = $"Không đọc được tệp: {ex.Message}";
            IsGoogleError = false;
        }
    }

    [RelayCommand]
    private async Task PickFileAsync()
    {
        if (_dialogs.PickKeywordFile() is { } path)
        {
            await ImportFileAsync(path);
        }
    }

    private bool CanPreview() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanPreview), IncludeCancelCommand = true)]
    private async Task PreviewAsync(CancellationToken ct)
    {
        var tab = SelectedTab;
        ClearMessages();
        ClearCandidates();
        if (!TryBuildRequest(tab, out var request, out var error))
        {
            ErrorText = error;
            return;
        }

        await RunAsync(tab, async () =>
        {
            var preview = await request(ct);
            ct.ThrowIfCancellationRequested();
            ShowPreview(tab, preview, append: false);
        });
    }

    private bool CanLoadMore() => !IsBusy && NextPageToken is not null && SelectedTab == GoogleAdsTab;

    [RelayCommand(CanExecute = nameof(CanLoadMore), IncludeCancelCommand = true)]
    private Task LoadMoreAsync(CancellationToken ct)
    {
        var state = _tabs[GoogleAdsTab];
        if (state.Seed is not { } seed || NextPageToken is not { } token)
        {
            return Task.CompletedTask;
        }

        ClearMessages();
        return RunAsync(GoogleAdsTab, async () =>
        {
            var preview = await _service.PreviewIdeasAsync(seed, token, ct);
            ct.ThrowIfCancellationRequested();
            ShowPreview(GoogleAdsTab, preview, append: true);
        });
    }

    [RelayCommand]
    private void ApplyThreshold() => ChangeRows(() => ApplyThresholdTo(Candidates));

    private bool CanSave() => !IsBusy && CheckedCount > 0;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var tab = SelectedTab;
        var chosen = Candidates.Where(c => c.IsChecked && c.IsEnabled).Select(c => c.Candidate).ToList();
        var source = tab switch
        {
            GoogleAdsTab => KeywordSource.GoogleAds,
            SearchConsoleTab => KeywordSource.SearchConsole,
            _ => KeywordSource.Manual,
        };
        var group = string.IsNullOrWhiteSpace(GroupName) ? null : KeywordInput.Clean(GroupName);
        var alreadyInBank = Candidates.Count(c => c.Candidate.Status == CandidateStatus.Existing);

        ClearMessages();
        _saving = true;
        await RunAsync(tab, async () =>
        {
            var result = await _service.ImportAsync(chosen, source, group, CancellationToken.None);
            result = result with { Skipped = result.Skipped + alreadyInBank };
            if (tab == ManualTab)
            {
                ManualText = string.Empty;
            }

            _tabs[tab].Clear();
            Restore(tab);
            IsOpen = false;
            Imported?.Invoke(this, result);
        });
        _saving = false;
    }

    private bool CanAiFilter() => !IsBusy && CheckedCount > 0 && SelectedAiModel is not null;

    /// <summary>Gửi các từ đang tick cho AI theo lô; từ bị loại chỉ bỏ tick. Hủy giữa chừng vẫn giữ các lô đã xong.</summary>
    [RelayCommand(CanExecute = nameof(CanAiFilter), IncludeCancelCommand = true)]
    private async Task AiFilterAsync(CancellationToken ct)
    {
        if (SelectedAiModel is not { } model)
        {
            return;
        }

        // Giữ nguyên các dòng này dù người dùng đổi tab hay sắp xếp lại bảng trong lúc AI chạy.
        var rows = Candidates.Where(c => c.IsChecked && c.IsEnabled).ToList();
        var total = (rows.Count + KeywordService.AiFilterLotSize - 1) / KeywordService.AiFilterLotSize;
        var uncheckedCount = 0;
        string? firstError = null;
        _filterErrorShown = false;
        ErrorText = null;
        IsGoogleError = false;
        await RunAsync(ManualTab, async () =>
        {
            ProgressText = $"Đang lọc bằng AI… lô 1/{total}";
            await foreach (var lot in _service.FilterWithAiAsync([.. rows.Select(r => r.Text)], Topic.Trim(), model, ct))
            {
                ChangeRows(() =>
                {
                    for (var i = 0; i < lot.Verdicts.Count; i++)
                    {
                        rows[lot.Start + i].ApplyVerdict(lot.Verdicts[i]);
                    }
                });

                uncheckedCount += lot.Verdicts.Count(v => v == KeywordVerdict.Unchecked);
                firstError ??= lot.Error;

                // Báo ngay khi có lô lỗi, để người dùng biết lý do mà hủy sớm. Panel đã đóng thì thôi.
                if (uncheckedCount > 0 && IsOpen && (firstError is not null || lot.Number == lot.Total))
                {
                    ErrorText = string.Create(
                        KeywordRowViewModel.Vietnamese, $"AI chưa kiểm tra {uncheckedCount:N0} từ: {firstError ?? "AI bỏ sót khi trả lời."}");
                }

                if (lot.Number < lot.Total)
                {
                    ProgressText = $"Đang lọc bằng AI… lô {lot.Number + 1}/{lot.Total}";
                }
            }
        });
    }

    /// <summary>Đọc lại danh sách AI đang bật; giữ lựa chọn trong phiên nếu AI đó vẫn còn.</summary>
    public void RefreshAiModels()
    {
        var previous = SelectedAiModel;
        AiModels.Clear();
        foreach (var model in _service.ListAiModels())
        {
            AiModels.Add(model);
        }

        SelectedAiModel = AiModels.FirstOrDefault(m => m == previous)
            ?? AiModels.FirstOrDefault(m => m.IsDefault)
            ?? AiModels.FirstOrDefault();
        HasAiModels = AiModels.Count > 0;
        ShowAiSelector = AiModels.Count > 1;
    }

    [RelayCommand]
    private void OpenAiSettings() => SettingsOpener?.Invoke(SettingsViewModel.AiTab);

    [RelayCommand]
    private void OpenSettings() => SettingsOpener?.Invoke(SettingsViewModel.GoogleServicesTab);

    private bool TryBuildRequest(int tab, out Func<CancellationToken, Task<ImportPreview>> request, out string? error)
    {
        request = _ => Task.FromResult(new ImportPreview([], null, null));
        error = null;
        switch (tab)
        {
            case ManualTab:
                if (string.IsNullOrWhiteSpace(ManualText))
                {
                    error = "Dán hoặc gõ từ khóa, mỗi dòng một từ.";
                    return false;
                }

                var text = ManualText;
                request = ct => _service.PreviewManualAsync(text, _lookupProgress, ct);
                return true;

            case GoogleAdsTab:
                if (BuildSeed(out error) is not { } seed)
                {
                    return false;
                }

                _tabs[GoogleAdsTab].Seed = seed;
                request = ct => _service.PreviewIdeasAsync(seed, null, ct);
                return true;

            default:
                if (string.IsNullOrWhiteSpace(SelectedSite))
                {
                    error = SiteOptions.Count == 0
                        ? "Chưa có website nào trong Search Console của tài khoản Google đang đăng nhập."
                        : "Chọn website.";
                    IsGoogleError = SiteOptions.Count == 0;
                    return false;
                }

                var (site, period, min) = (SelectedSite, Period, Math.Max(0, MinImpressions));
                request = ct => _service.PreviewSearchConsoleAsync(site, period, min, _lookupProgress, ct);
                return true;
        }
    }

    private KeywordIdeaSeed? BuildSeed(out string? error)
    {
        error = null;
        switch (SeedKind)
        {
            case KeywordSeedKind.Url:
                if (string.IsNullOrWhiteSpace(SeedUrl))
                {
                    error = "Nhập URL trang.";
                    return null;
                }

                return new KeywordIdeaSeed(KeywordSeedKind.Url, [], SeedUrl.Trim(), null);

            case KeywordSeedKind.Site:
                if (string.IsNullOrWhiteSpace(SeedSite))
                {
                    error = "Nhập tên miền.";
                    return null;
                }

                return new KeywordIdeaSeed(KeywordSeedKind.Site, [], null, SeedSite.Trim());

            default:
                var seeds = SeedKeywords.Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries)
                    .Select(KeywordInput.Clean)
                    .Where(s => s.Length > 0)
                    .DistinctBy(KeywordInput.Key)
                    .ToList();
                if (seeds.Count is 0 or > MaxSeeds)
                {
                    error = $"Nhập từ 1 đến {MaxSeeds} từ khóa gốc.";
                    return null;
                }

                return new KeywordIdeaSeed(KeywordSeedKind.Keywords, seeds, null, null);
        }
    }

    private void ShowPreview(int tab, ImportPreview preview, bool append)
    {
        var state = _tabs[tab];
        var known = state.Candidates.Select(c => KeywordInput.Key(c.Text)).ToHashSet(StringComparer.Ordinal);
        var rows = preview.Candidates
            .Where(c => known.Add(KeywordInput.Key(c.Text)))
            .Select(c => new KeywordCandidateViewModel(c))
            .ToList();
        if (tab == GoogleAdsTab)
        {
            ApplyThresholdTo(rows);
        }

        if (!append)
        {
            state.Clear();
        }

        state.Candidates.AddRange(rows);
        state.NextPageToken = preview.NextPageToken;
        state.Warning = preview.MetricsWarning;
        if (SelectedTab == tab)
        {
            Restore(tab);
        }
    }

    private void ApplyThresholdTo(IEnumerable<KeywordCandidateViewModel> rows)
    {
        var threshold = ParseThreshold();
        foreach (var row in rows)
        {
            row.IsChecked = row.IsEnabled && !row.IsFilteredOut && row.Volume >= threshold;
        }
    }

    private long ParseThreshold()
    {
        var digits = new string([.. ThresholdText.Where(char.IsAsciiDigit)]);
        return digits.Length > 0 && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private async Task RunAsync(int tab, Func<Task> action)
    {
        IsBusy = true;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Hủy: không giữ bản xem trước dở dang, không lưu gì.
        }
        catch (KeywordSourceException ex)
        {
            ErrorText = ex.Message;
            IsGoogleError = tab != ManualTab;
        }
        catch (Exception ex)
        {
            ErrorText = $"Không thực hiện được: {ex.Message}";
            IsGoogleError = false;
        }
        finally
        {
            IsBusy = false;
            ProgressText = string.Empty;
            _filterErrorShown = false;
        }
    }

    private async Task LoadSitesAsync()
    {
        _sitesLoaded = true;
        try
        {
            var sites = await _service.ListSearchConsoleSitesAsync(CancellationToken.None);
            SiteOptions.Clear();
            foreach (var site in sites)
            {
                SiteOptions.Add(site);
            }

            SelectedSite ??= SiteOptions.FirstOrDefault();
        }
        catch (Exception ex)
        {
            // Lần sau mở tab sẽ thử lại.
            _sitesLoaded = false;
            ErrorText = ex is KeywordSourceException ? ex.Message : $"Không tải được danh sách website: {ex.Message}";
            IsGoogleError = true;
        }
    }

    private void UpdateManualCounter()
    {
        var lines = KeywordInput.Lines(ManualText)
            .Select(KeywordInput.Clean)
            .ToList();
        var invalid = lines.Count(l => !KeywordInput.IsValid(l));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var duplicates = lines.Where(KeywordInput.IsValid).Count(l => !seen.Add(KeywordInput.Key(l)));
        ManualCounterText = $"{lines.Count} dòng · {duplicates} trùng · {invalid} không hợp lệ";
    }

    private void Store(int tab)
    {
        if (_syncing)
        {
            return;
        }

        var state = _tabs[tab];
        state.Candidates.Clear();
        state.Candidates.AddRange(Candidates);
        state.NextPageToken = NextPageToken;
        state.Warning = WarningText;
    }

    private void Restore(int tab)
    {
        _syncing = true;
        try
        {
            var state = _tabs[tab];
            foreach (var row in Candidates)
            {
                row.PropertyChanged -= OnCandidateChanged;
            }

            Candidates.Clear();
            foreach (var row in state.Candidates)
            {
                row.PropertyChanged += OnCandidateChanged;
                Candidates.Add(row);
            }

            NextPageToken = state.NextPageToken;
            WarningText = state.Warning;
            UpdateCounts();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void ClearCandidates()
    {
        _tabs[SelectedTab].Clear();
        Restore(SelectedTab);
    }

    private void ClearMessages()
    {
        ErrorText = null;
        IsGoogleError = false;
        WarningText = null;
    }

    /// <summary>Đổi nhiều dòng một lượt rồi mới đếm lại một lần; đếm lại sau từng dòng làm treo bảng hàng chục nghìn từ.</summary>
    private void ChangeRows(Action change)
    {
        _changingRows = true;
        try
        {
            change();
        }
        finally
        {
            _changingRows = false;
            UpdateCounts();
        }
    }

    private void OnCandidateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_changingRows && e.PropertyName == nameof(KeywordCandidateViewModel.IsChecked))
        {
            UpdateCounts();
        }
    }

    /// <summary>
    /// Ô "chọn tất cả" ở tiêu đề bảng: true khi mọi từ thêm được đều đã tích, false khi chưa tích từ nào, null khi tích một phần.
    /// Gán true/false để tích/bỏ tích mọi từ thêm được (từ đã có trong kho thì không đổi).
    /// Từ bị regex hoặc AI loại không được tính và không được tích theo; muốn giữ thì tích riêng từng từ.
    /// </summary>
    public bool? AllChecked
    {
        get
        {
            var pickable = Candidates.Where(c => c.IsEnabled && !c.IsFilteredOut).ToList();
            return CheckedCount == 0 ? false : pickable.Count > 0 && pickable.All(c => c.IsChecked) ? true : null;
        }
        set
        {
            var check = value == true;
            ChangeRows(() =>
            {
                foreach (var row in Candidates.Where(c => c.IsEnabled))
                {
                    row.IsChecked = check && !row.IsFilteredOut;
                }
            });
        }
    }

    private void UpdateCounts()
    {
        CheckedCount = Candidates.Count(c => c.IsChecked && c.IsEnabled);
        OnPropertyChanged(nameof(AllChecked));
        HasCandidates = Candidates.Count > 0;
        var newCount = Candidates.Count(c => c.Candidate.Status == CandidateStatus.New);
        var filteredOut = Candidates.Count(c => c.IsFilteredOut);
        CandidateSummary = !HasCandidates ? string.Empty
            : $"{Candidates.Count} kết quả · {newCount} từ mới" + (filteredOut > 0 ? $" · {filteredOut} từ bị loại" : string.Empty);
    }

    /// <summary>Lấy cột đầu của CSV; tự nhận dấu phân cách (phẩy, chấm phẩy hoặc tab) và bỏ ngoặc kép.</summary>
    private static IEnumerable<string> CsvFirstColumn(string text)
    {
        var separator = new[] { ',', ';', '\t' }
            .Select(c => (Char: c, Count: CountOutsideQuotes(text, c)))
            .OrderByDescending(x => x.Count)
            .First().Char;
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            yield return FirstField(line, separator);
        }
    }

    private static int CountOutsideQuotes(string text, char c)
    {
        var count = 0;
        var quoted = false;
        foreach (var ch in text)
        {
            if (ch == '"')
            {
                quoted = !quoted;
            }
            else if (ch == c && !quoted)
            {
                count++;
            }
        }

        return count;
    }

    private static string FirstField(string line, char separator)
    {
        if (!line.StartsWith('"'))
        {
            var end = line.IndexOf(separator, StringComparison.Ordinal);
            return (end < 0 ? line : line[..end]).Trim();
        }

        var field = new StringBuilder();
        for (var i = 1; i < line.Length; i++)
        {
            if (line[i] != '"')
            {
                field.Append(line[i]);
            }
            else if (i + 1 < line.Length && line[i + 1] == '"')
            {
                field.Append('"');
                i++;
            }
            else
            {
                break;
            }
        }

        return field.ToString().Trim();
    }

    private sealed class TabPreview
    {
        public List<KeywordCandidateViewModel> Candidates { get; } = [];

        public string? NextPageToken { get; set; }

        public string? Warning { get; set; }

        public KeywordIdeaSeed? Seed { get; set; }

        public void Clear()
        {
            Candidates.Clear();
            NextPageToken = null;
            Warning = null;
        }
    }
}
