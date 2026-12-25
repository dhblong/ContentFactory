using System.IO;
using System.Text;
using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class KeywordImportViewModelTests
{
    private readonly FakeKeywordService _service = new();
    private readonly FakeDialogService _dialogs = new();

    private KeywordImportViewModel Create() => new(_service, _dialogs);

    private static KeywordCandidate Candidate(string text, long? volume, CandidateStatus status = CandidateStatus.New, string? mergedInto = null) =>
        new(text, KeywordMetrics.Empty with { AvgMonthlySearches = volume }, status, mergedInto, null);

    private static ImportPreview Preview(params KeywordCandidate[] candidates) => new(candidates, null, null);

    [Fact]
    public void Manual_counter_counts_lines_duplicates_and_invalid()
    {
        var vm = Create();

        vm.ManualText = "đèn ngủ\r\n\r\nĐèn  Ngủ\n\u0111e\u0300n ba\u0300n\nđèn bàn\n" + new string('a', 81) + "\n   \n";

        Assert.Equal("5 dòng · 2 trùng · 1 không hợp lệ", vm.ManualCounterText);
    }

    [Fact]
    public void Manual_counter_reads_the_first_cell_of_pasted_excel_rows()
    {
        var vm = Create();

        vm.ManualText = "đèn ngủ\t1.200\tCao\nĐèn ngủ\t900\n\t5\n";

        Assert.Equal("2 dòng · 1 trùng · 0 không hợp lệ", vm.ManualCounterText);
    }

    [Fact]
    public async Task Manual_preview_shows_lot_progress_while_it_runs()
    {
        _service.ManualProgress.AddRange([new(0, 3), new(1, 3)]);
        _service.ManualPreview = _ => Preview(Candidate("a", 1));
        _service.PreviewGate = new TaskCompletionSource();
        var vm = Create();
        vm.ManualText = "a";

        var running = vm.PreviewCommand.ExecuteAsync(null);
        Assert.Equal("Đang tra lượng tìm kiếm… lô 1/3", vm.ProgressText);
        _service.PreviewGate.SetResult();
        await running;

        Assert.Equal(string.Empty, vm.ProgressText);
    }

    [Fact]
    public async Task Closing_while_more_ideas_load_drops_that_page()
    {
        _service.IdeasPreview = (_, token) => token is null ? new ImportPreview([Candidate("a", 1)], null, "p2") : Preview(Candidate("b", 2));
        var vm = Create();
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        vm.SeedKeywords = "đèn";
        await vm.PreviewCommand.ExecuteAsync(null);
        _service.PreviewGate = new TaskCompletionSource();

        var loading = vm.LoadMoreCommand.ExecuteAsync(null);
        Assert.True(vm.RequestClose());
        _service.PreviewGate.SetResult();
        await loading;

        Assert.Empty(vm.Candidates);
        Assert.Null(vm.NextPageToken);
    }

    [Fact]
    public async Task Esc_while_saving_is_ignored_and_the_save_finishes()
    {
        _service.ManualPreview = _ => Preview(Candidate("a", 1));
        var vm = Create();
        await vm.OpenAsync();
        vm.ManualText = "a";
        await vm.PreviewCommand.ExecuteAsync(null);
        _service.ImportGate = new TaskCompletionSource();

        var saving = vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.RequestClose());
        _service.ImportGate.SetResult();
        await saving;

        Assert.Empty(_dialogs.Confirmations);
        Assert.False(vm.IsOpen);
        Assert.Single(_service.Imports);
    }

    [Fact]
    public async Task Csv_import_takes_first_column_and_unquotes()
    {
        var vm = Create();
        vm.ManualText = "có sẵn";
        var comma = Path.Combine(Path.GetTempPath(), $"kw-{Guid.NewGuid():N}.csv");
        var semicolon = Path.Combine(Path.GetTempPath(), $"kw-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(comma, "\"đèn ngủ, gỗ\",100\r\nđèn bàn,50\r\n\r\n\"nói \"\"to\"\"\",1\r\n", new UTF8Encoding(true), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(semicolon, "đèn trần;1.500\nđèn tường;2\n", Encoding.UTF8, TestContext.Current.CancellationToken);
        try
        {
            await vm.ImportFileAsync(comma);
            await vm.ImportFileAsync(semicolon);
        }
        finally
        {
            File.Delete(comma);
            File.Delete(semicolon);
        }

        Assert.Equal("có sẵn\nđèn ngủ, gỗ\nđèn bàn\nnói \"to\"\nđèn trần\nđèn tường", vm.ManualText);
    }

    [Fact]
    public async Task Threshold_ticks_only_selectable_rows_at_or_above()
    {
        _service.ManualPreview = _ => Preview(
            Candidate("a", 500), Candidate("b", 99), Candidate("c", null), Candidate("d", 900, CandidateStatus.Existing),
            Candidate("e", null, CandidateStatus.Merged, "a"), Candidate("f", 100));
        var vm = Create();
        vm.ManualText = "x";
        await vm.PreviewCommand.ExecuteAsync(null);
        Assert.Equal([true, true, true, false, false, true], vm.Candidates.Select(c => c.IsChecked));

        vm.ThresholdText = "100";
        vm.ApplyThresholdCommand.Execute(null);

        Assert.Equal([true, false, false, false, false, true], vm.Candidates.Select(c => c.IsChecked));
    }

    [Fact]
    public async Task Google_ads_preview_applies_the_remembered_threshold()
    {
        _service.IdeasPreview = (_, _) => Preview(Candidate("a", 500), Candidate("b", 20), Candidate("c", null, CandidateStatus.Merged, "a"));
        var vm = Create();
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        vm.SeedKeywords = "đèn ngủ, đèn bàn\nđèn trần";
        vm.ThresholdText = "100";

        await vm.PreviewCommand.ExecuteAsync(null);

        Assert.Equal(["đèn ngủ", "đèn bàn", "đèn trần"], _service.IdeaCalls.Single().Seed.Keywords);
        Assert.Equal([true, false, false], vm.Candidates.Select(c => c.IsChecked));
        Assert.Equal("Đã gộp vào \"a\"", vm.Candidates[2].StatusText);
    }

    [Fact]
    public async Task Existing_and_invalid_rows_cannot_be_ticked()
    {
        _service.ManualPreview = _ => Preview(Candidate("a", 1, CandidateStatus.Existing), Candidate("b", null, CandidateStatus.Invalid));
        var vm = Create();
        vm.ManualText = "x";

        await vm.PreviewCommand.ExecuteAsync(null);

        Assert.All(vm.Candidates, c => Assert.False(c.IsEnabled));
        Assert.Equal(["Đã có trong kho", "Không hợp lệ"], vm.Candidates.Select(c => c.StatusText));
        vm.Candidates[0].IsChecked = true;
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_text_and_enabled_follow_ticked_count()
    {
        _service.ManualPreview = _ => Preview(Candidate("a", 1), Candidate("b", 2));
        var vm = Create();
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.ManualText = "x";

        await vm.PreviewCommand.ExecuteAsync(null);
        Assert.Equal("Thêm 2 từ khóa", vm.SaveText);
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.Candidates[0].IsChecked = false;
        vm.Candidates[1].IsChecked = false;
        Assert.Equal("Thêm 0 từ khóa", vm.SaveText);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancel_preview_keeps_no_candidates_and_reenables_buttons()
    {
        _service.ManualPreview = _ => Preview(Candidate("a", 1));
        _service.PreviewGate = new TaskCompletionSource();
        var vm = Create();
        vm.ManualText = "x";

        var preview = vm.PreviewCommand.ExecuteAsync(null);
        Assert.True(vm.IsBusy);
        Assert.Equal("Đang lấy…", vm.PreviewText);
        vm.PreviewCancelCommand.Execute(null);
        await preview;

        Assert.False(vm.IsBusy);
        Assert.Empty(vm.Candidates);
        Assert.Equal("Xem trước", vm.PreviewText);
        Assert.True(vm.PreviewCommand.CanExecute(null));
        Assert.Empty(_service.Imports);
    }

    [Fact]
    public async Task Close_with_candidates_asks_confirmation()
    {
        _service.ManualPreview = _ => Preview(Candidate("a", 1));
        var vm = Create();
        await vm.OpenAsync();
        vm.ManualText = "x";
        await vm.PreviewCommand.ExecuteAsync(null);

        _dialogs.ConfirmAnswer = false;
        Assert.False(vm.RequestClose());
        Assert.True(vm.IsOpen);

        _dialogs.ConfirmAnswer = true;
        Assert.True(vm.RequestClose());
        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Candidates);
        Assert.Equal("x", vm.ManualText);
        Assert.Equal(2, _dialogs.Confirmations.Count);

        await vm.OpenAsync();
        Assert.True(vm.RequestClose());
        Assert.Equal(2, _dialogs.Confirmations.Count);
    }

    [Fact]
    public async Task Google_not_connected_sets_settings_hint()
    {
        _service.PreviewError = new KeywordSourceException("Chưa đăng nhập Google. Vào Cài đặt → Google để đăng nhập.");
        _service.IdeasPreview = (_, _) => Preview();
        int? opened = null;
        var vm = Create();
        vm.SettingsOpener = tab => opened = tab;
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        vm.SeedKeywords = "đèn ngủ";

        await vm.PreviewCommand.ExecuteAsync(null);
        vm.OpenSettingsCommand.Execute(null);

        Assert.Equal("Chưa đăng nhập Google. Vào Cài đặt → Google để đăng nhập.", vm.ErrorText);
        Assert.True(vm.NeedsGoogleSettings);
        Assert.Equal(SettingsViewModel.GoogleServicesTab, opened);
    }

    [Fact]
    public async Task Manual_preview_shows_metrics_warning_but_still_saves()
    {
        _service.ManualPreview = _ => new ImportPreview([Candidate("a", null)], "Không lấy được lượng tìm kiếm: hết hạn.", null);
        var vm = Create();
        vm.ManualText = "a";

        await vm.PreviewCommand.ExecuteAsync(null);
        Assert.Equal("Không lấy được lượng tìm kiếm: hết hạn.", vm.WarningText);
        Assert.True(vm.NeedsGoogleSettings);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(KeywordSource.Manual, Assert.Single(_service.Imports).Source);
        Assert.Equal("", vm.ManualText);
    }

    [Fact]
    public async Task Search_console_tab_loads_sites_once()
    {
        _service.Sites.AddRange(["sc-domain:a.vn", "https://b.vn/"]);
        var vm = Create();

        vm.SelectedTab = KeywordImportViewModel.SearchConsoleTab;
        await vm.SitesLoading;
        vm.SelectedTab = KeywordImportViewModel.ManualTab;
        vm.SelectedTab = KeywordImportViewModel.SearchConsoleTab;
        await vm.SitesLoading;

        Assert.Equal(1, _service.SitesLoads);
        Assert.Equal(["sc-domain:a.vn", "https://b.vn/"], vm.SiteOptions);
        Assert.Equal("sc-domain:a.vn", vm.SelectedSite);
    }

    [Fact]
    public async Task Each_tab_keeps_its_own_preview()
    {
        _service.ManualPreview = _ => Preview(Candidate("tay", 1));
        _service.IdeasPreview = (_, _) => Preview(Candidate("ads", 1000));
        var vm = Create();
        vm.ManualText = "tay";
        await vm.PreviewCommand.ExecuteAsync(null);

        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        Assert.Empty(vm.Candidates);
        vm.SeedKeywords = "đèn";
        await vm.PreviewCommand.ExecuteAsync(null);

        vm.SelectedTab = KeywordImportViewModel.ManualTab;
        Assert.Equal(["tay"], vm.Candidates.Select(c => c.Text));
    }

    [Fact]
    public async Task Load_more_appends_the_next_page_without_duplicates()
    {
        _service.IdeasPreview = (_, token) => token is null
            ? new ImportPreview([Candidate("a", 500), Candidate("b", 400)], null, "p2")
            : new ImportPreview([Candidate("b", 400), Candidate("c", 300)], null, null);
        var vm = Create();
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        vm.SeedKeywords = "đèn";
        await vm.PreviewCommand.ExecuteAsync(null);
        Assert.True(vm.LoadMoreCommand.CanExecute(null));

        await vm.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(["a", "b", "c"], vm.Candidates.Select(c => c.Text));
        Assert.Equal("p2", _service.IdeaCalls[1].PageToken);
        Assert.False(vm.LoadMoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task Seed_keywords_must_be_one_to_twenty()
    {
        var vm = Create();
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        vm.SeedKeywords = string.Join(",", Enumerable.Range(1, 21).Select(i => $"từ {i}"));

        await vm.PreviewCommand.ExecuteAsync(null);

        Assert.Equal("Nhập từ 1 đến 20 từ khóa gốc.", vm.ErrorText);
        Assert.Empty(_service.IdeaCalls);
    }

    [Fact]
    public async Task Save_raises_imported_with_source_of_tab()
    {
        _service.SearchConsolePreview = (_, _, _) => new ImportPreview(
            [new KeywordCandidate("đèn ngủ", KeywordMetrics.Empty, CandidateStatus.New, null, new SearchStats(120, 4, 6.3))], null, null);
        _service.Sites.Add("sc-domain:a.vn");
        var vm = Create();
        await vm.OpenAsync();
        ImportResult? imported = null;
        vm.Imported += (_, result) => imported = result;
        vm.SelectedTab = KeywordImportViewModel.SearchConsoleTab;
        await vm.SitesLoading;
        vm.GroupName = " đèn ";

        await vm.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(("120", "4", "6,3"), (vm.Candidates[0].ImpressionsText, vm.Candidates[0].ClicksText, vm.Candidates[0].PositionText));
        await vm.SaveCommand.ExecuteAsync(null);

        var import = Assert.Single(_service.Imports);
        Assert.Equal((KeywordSource.SearchConsole, "đèn"), (import.Source, import.Group));
        Assert.Equal(1, imported?.Added);
        Assert.False(vm.IsOpen);
        Assert.Empty(vm.Candidates);
    }

    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", false);
    private static readonly AiModelChoice Claude = new("Claude", AiKind.Claude, "k", "opus", "", true);

    /// <summary>Panel đã mở, có 2 AI và bản xem trước của tab Nhập tay.</summary>
    private async Task<KeywordImportViewModel> CreatePreviewed(params KeywordCandidate[] candidates)
    {
        _service.AiModels.AddRange([Gemini, Claude]);
        _service.ManualPreview = _ => Preview(candidates);
        var vm = Create();
        await vm.OpenAsync();
        vm.ManualText = "x";
        await vm.PreviewCommand.ExecuteAsync(null);
        return vm;
    }

    private static AiFilterLot Lot(int number, int total, int start, params KeywordVerdict[] verdicts) => new(number, total, start, verdicts, null);

    [Fact]
    public async Task Strange_keywords_start_unticked_but_can_be_ticked_and_saved()
    {
        var vm = await CreatePreviewed(Candidate("đèn", 500), Candidate("@@đèn", null, CandidateStatus.Strange));
        var strange = vm.Candidates[1];

        Assert.Equal((false, true, "Ký tự lạ"), (strange.IsChecked, strange.IsEnabled, strange.StatusText));
        Assert.Equal("2 kết quả · 1 từ mới · 1 từ bị loại", vm.CandidateSummary);
        strange.IsChecked = true;
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(["đèn", "@@đèn"], _service.Imports.Single().Chosen.Select(c => c.Text));
    }

    [Fact]
    public async Task Ai_filter_sends_only_ticked_words_and_unticks_rejected_ones()
    {
        var vm = await CreatePreviewed(Candidate("a", 1), Candidate("bỏ", 1), Candidate("b", 1), Candidate("c", 1), Candidate("d", 1));
        vm.Candidates[1].IsChecked = false;
        vm.Topic = "đèn trang trí";
        _service.FilterLots.Add(Lot(1, 1, 0, KeywordVerdict.Keep, KeywordVerdict.Junk, KeywordVerdict.OffTopic, KeywordVerdict.Unchecked));

        await vm.AiFilterCommand.ExecuteAsync(null);

        var call = Assert.Single(_service.FilterCalls);
        Assert.Equal(["a", "b", "c", "d"], call.Keywords);
        Assert.Equal(("đèn trang trí", Claude), (call.Topic, call.Model));
        Assert.Equal([true, false, false, false, true], vm.Candidates.Select(c => c.IsChecked));
        Assert.Equal(["Mới", "Mới", "AI: từ rác", "AI: lạc chủ đề", "AI chưa kiểm tra"], vm.Candidates.Select(c => c.StatusText));
        Assert.Equal("5 kết quả · 5 từ mới · 2 từ bị loại", vm.CandidateSummary);
        Assert.Equal("AI chưa kiểm tra 1 từ: AI bỏ sót khi trả lời.", vm.ErrorText);
        Assert.Equal(2, vm.CheckedCount);
    }

    [Fact]
    public async Task Threshold_and_select_all_do_not_bring_rejected_words_back()
    {
        var vm = await CreatePreviewed(Candidate("a", 500), Candidate("b", 500), Candidate("@@c", 500, CandidateStatus.Strange));
        _service.FilterLots.Add(Lot(1, 1, 0, KeywordVerdict.Keep, KeywordVerdict.Junk));
        await vm.AiFilterCommand.ExecuteAsync(null);

        Assert.True(vm.AllChecked);
        vm.ApplyThresholdCommand.Execute(null);
        Assert.Equal([true, false, false], vm.Candidates.Select(c => c.IsChecked));

        vm.AllChecked = false;
        Assert.Equal(0, vm.CheckedCount);
        vm.AllChecked = true;
        Assert.Equal([true, false, false], vm.Candidates.Select(c => c.IsChecked));

        vm.Candidates[1].IsChecked = true;
        vm.Candidates[0].IsChecked = false;
        Assert.Null(vm.AllChecked);
        vm.AllChecked = false;
        Assert.Equal(0, vm.CheckedCount);
    }

    [Fact]
    public async Task Cancelling_the_ai_filter_keeps_finished_lots()
    {
        var vm = await CreatePreviewed([.. Enumerable.Range(1, 251).Select(i => Candidate($"từ {i}", 1))]);
        _service.FilterLots.Add(Lot(1, 2, 0, [.. Enumerable.Repeat(KeywordVerdict.Junk, 250)]));
        _service.FilterLots.Add(Lot(2, 2, 250, KeywordVerdict.Junk));
        _service.FilterGate = new TaskCompletionSource();

        var running = vm.AiFilterCommand.ExecuteAsync(null);
        Assert.Equal("Đang lọc bằng AI… lô 2/2", vm.ProgressText);
        Assert.True(vm.IsBusy);
        Assert.False(vm.AiFilterCommand.CanExecute(null));
        vm.CancelBusyCommand.Execute(null);
        await running;

        Assert.False(vm.IsBusy);
        Assert.Null(vm.ErrorText);
        Assert.Equal(1, vm.CheckedCount);
        Assert.Equal("Mới", vm.Candidates[250].StatusText);
    }

    [Fact]
    public async Task A_failed_lot_is_reported_and_keeps_its_words_ticked()
    {
        _service.AiModels.Add(Gemini);
        _service.ManualPreview = _ => new ImportPreview([Candidate("a", 1), Candidate("b", 1)], "Không tra được lượng tìm kiếm", null);
        var vm = Create();
        await vm.OpenAsync();
        vm.ManualText = "x";
        await vm.PreviewCommand.ExecuteAsync(null);
        _service.FilterLots.Add(new AiFilterLot(1, 2, 0, [KeywordVerdict.Unchecked], "Gemini lỗi: hết hạn mức"));
        _service.FilterLots.Add(Lot(2, 2, 1, KeywordVerdict.Junk));

        await vm.AiFilterCommand.ExecuteAsync(null);

        Assert.Equal("AI chưa kiểm tra 1 từ: Gemini lỗi: hết hạn mức", vm.ErrorText);
        Assert.False(vm.IsGoogleError);
        Assert.Equal("Không tra được lượng tìm kiếm", vm.WarningText);
        Assert.Equal([true, false], vm.Candidates.Select(c => c.IsChecked));
    }

    [Fact]
    public async Task Switching_tab_while_filtering_updates_the_original_tab()
    {
        var vm = await CreatePreviewed(Candidate("a", 1), Candidate("b", 1));
        _service.FilterLots.Add(Lot(1, 2, 0, KeywordVerdict.Keep));
        _service.FilterLots.Add(Lot(2, 2, 1, KeywordVerdict.Junk));
        _service.FilterGate = new TaskCompletionSource();

        var running = vm.AiFilterCommand.ExecuteAsync(null);
        vm.SelectedTab = KeywordImportViewModel.GoogleAdsTab;
        _service.FilterGate.SetResult();
        await running;
        Assert.Empty(vm.Candidates);
        Assert.Equal(string.Empty, vm.CandidateSummary);
        vm.SelectedTab = KeywordImportViewModel.ManualTab;

        Assert.Equal([true, false], vm.Candidates.Select(c => c.IsChecked));
        Assert.Equal(1, vm.CheckedCount);
    }

    [Fact]
    public async Task Closing_while_filtering_stops_it()
    {
        var vm = await CreatePreviewed(Candidate("a", 1), Candidate("b", 1));
        _service.FilterLots.Add(new AiFilterLot(1, 2, 0, [KeywordVerdict.Unchecked], "lỗi"));
        _service.FilterLots.Add(Lot(2, 2, 1, KeywordVerdict.Junk));
        _service.FilterGate = new TaskCompletionSource();

        var running = vm.AiFilterCommand.ExecuteAsync(null);
        Assert.True(vm.RequestClose());
        await running;

        Assert.False(vm.IsBusy);
        Assert.Null(vm.ErrorText);
        Assert.Empty(vm.Candidates);
    }

    [Fact]
    public async Task Ai_filter_needs_a_model_and_a_ticked_word()
    {
        var vm = await CreatePreviewed(Candidate("a", 1));
        Assert.Equal((true, true, Claude), (vm.HasAiModels, vm.ShowAiSelector, vm.SelectedAiModel));
        Assert.True(vm.AiFilterCommand.CanExecute(null));
        vm.Candidates[0].IsChecked = false;
        Assert.False(vm.AiFilterCommand.CanExecute(null));
        vm.Candidates[0].IsChecked = true;

        vm.SelectedAiModel = Gemini;
        vm.RefreshAiModels();
        Assert.Equal(Gemini, vm.SelectedAiModel);
        _service.AiModels.Clear();
        vm.RefreshAiModels();
        Assert.Equal((false, false), (vm.HasAiModels, vm.ShowAiSelector));
        Assert.False(vm.AiFilterCommand.CanExecute(null));

        int? opened = null;
        vm.SettingsOpener = tab => opened = tab;
        vm.OpenAiSettingsCommand.Execute(null);
        Assert.Equal(SettingsViewModel.AiTab, opened);
    }

    [Fact]
    public async Task An_ai_error_shows_at_once_and_survives_cancelling()
    {
        var vm = await CreatePreviewed(Candidate("a", 1), Candidate("b", 1));
        _service.FilterLots.Add(new AiFilterLot(1, 2, 0, [KeywordVerdict.Unchecked], "Claude từ chối yêu cầu (HTTP 401)"));
        _service.FilterLots.Add(Lot(2, 2, 1, KeywordVerdict.Keep));
        _service.FilterGate = new TaskCompletionSource();

        var running = vm.AiFilterCommand.ExecuteAsync(null);
        Assert.Equal("AI chưa kiểm tra 1 từ: Claude từ chối yêu cầu (HTTP 401)", vm.ErrorText);
        vm.CancelBusyCommand.Execute(null);
        await running;

        Assert.Equal("AI chưa kiểm tra 1 từ: Claude từ chối yêu cầu (HTTP 401)", vm.ErrorText);
    }

    [Fact]
    public async Task A_strange_word_the_ai_keeps_is_an_ordinary_word_again()
    {
        var vm = await CreatePreviewed(Candidate("@đèn", 500, CandidateStatus.Strange));
        vm.Candidates[0].IsChecked = true;
        _service.FilterLots.Add(Lot(1, 1, 0, KeywordVerdict.Keep));

        await vm.AiFilterCommand.ExecuteAsync(null);
        vm.ApplyThresholdCommand.Execute(null);

        Assert.Equal((true, false, "AI: giữ lại"), (vm.Candidates[0].IsChecked, vm.Candidates[0].IsFilteredOut, vm.Candidates[0].StatusText));
        Assert.Equal("1 kết quả · 0 từ mới", vm.CandidateSummary);
    }

    [Fact]
    public async Task Bulk_ticking_recounts_once_not_once_per_row()
    {
        var vm = await CreatePreviewed([.. Enumerable.Range(1, 300).Select(i => Candidate($"từ {i}", i))]);
        var recounts = 0;
        vm.PropertyChanged += (_, e) => recounts += e.PropertyName == nameof(vm.AllChecked) ? 1 : 0;

        vm.AllChecked = false;
        Assert.Equal((1, 0), (recounts, vm.CheckedCount));
        vm.AllChecked = true;
        Assert.Equal((2, 300), (recounts, vm.CheckedCount));
        vm.ApplyThresholdCommand.Execute(null);
        Assert.Equal((3, 201), (recounts, vm.CheckedCount));

        _service.FilterLots.Add(Lot(1, 1, 0, [.. Enumerable.Repeat(KeywordVerdict.Junk, 201)]));
        await vm.AiFilterCommand.ExecuteAsync(null);
        Assert.Equal((4, 0), (recounts, vm.CheckedCount));
    }
}
