using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class KeywordsViewModelTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "g", "gemini-3-flash", "", false);
    private static readonly AiModelChoice Claude = new("Claude", AiKind.Claude, "c", "claude-opus-5-5", "", true);
    private readonly FakeKeywordService _service = new();
    private readonly FakeDialogService _dialogs = new();

    private KeywordsViewModel Create() => new(_service, _dialogs);

    private async Task<KeywordsViewModel> LoadedAsync()
    {
        var vm = Create();
        await vm.LoadCommand.ExecuteAsync(null);
        return vm;
    }

    private static KeywordRowViewModel Row(KeywordsViewModel vm, string text) => vm.Rows.Single(r => r.Text == text);

    [Fact]
    public async Task Summary_sums_visible_rows_and_counts_missing_metrics()
    {
        _service.Add("đèn trang trí", 146_300);
        _service.Add("đèn ngủ", 2_900);
        _service.Add("đèn mới", null);

        var vm = await LoadedAsync();

        Assert.Equal("3 từ khóa · tổng 149.200 lượt/tháng · 1 từ chưa có số liệu", vm.SummaryText);
        vm.SearchText = "ngủ";
        Assert.Equal("1 từ khóa · tổng 2.900 lượt/tháng", vm.SummaryText);
    }

    [Fact]
    public async Task Filter_by_group_and_min_volume()
    {
        var lamps = _service.AddGroup("đèn");
        _service.Add("đèn ngủ", 2_900, lamps.Id);
        _service.Add("đèn bàn", 300, lamps.Id);
        _service.Add("bàn gỗ", 9_000);

        var vm = await LoadedAsync();
        vm.SelectedGroup = vm.GroupFilters.Single(g => g.Group?.Id == lamps.Id);
        Assert.Equal(["đèn ngủ", "đèn bàn"], vm.VisibleRows.Select(r => r.Text));

        vm.MinVolumeText = "1000";
        Assert.Equal(["đèn ngủ"], vm.VisibleRows.Select(r => r.Text));

        vm.SelectedGroup = vm.GroupFilters[0];
        Assert.Equal(["bàn gỗ", "đèn ngủ"], vm.VisibleRows.Select(r => r.Text));

        vm.SearchText = "không có";
        Assert.Empty(vm.VisibleRows);
        Assert.True(vm.HasRows);
        Assert.Equal("Không có từ khóa khớp", vm.EmptyText);
    }

    [Fact]
    public async Task Sort_puts_missing_volume_last()
    {
        _service.Add("a", null);
        _service.Add("b", 10);
        _service.Add("c", 500);

        var vm = await LoadedAsync();

        Assert.Equal(["c", "b", "a"], vm.VisibleRows.Select(r => r.Text));
    }

    [Fact]
    public async Task Empty_bank_shows_first_keyword_hint()
    {
        var vm = await LoadedAsync();

        Assert.False(vm.HasRows);
        Assert.Equal("Kho từ khóa đang trống.", vm.EmptyText);
    }

    [Fact]
    public async Task Delete_confirmation_mentions_lsi_count()
    {
        var a = _service.Add("đèn ngủ", 100);
        var b = _service.Add("đèn bàn", 50);
        _service.AddLsi(a.Id, "gỗ óc chó", "ánh sáng vàng");
        _service.AddLsi(b.Id, "bàn học");
        var vm = await LoadedAsync();
        vm.SetSelectedRows([Row(vm, "đèn ngủ"), Row(vm, "đèn bàn")]);

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal("Xóa 2 từ khóa đã chọn và toàn bộ 3 LSI đi kèm?", Assert.Single(_dialogs.Confirmations));
        Assert.Equal([a.Id, b.Id], Assert.Single(_service.Deleted));
        Assert.Empty(vm.Rows);
        Assert.Equal("Đã xóa 2 từ khóa cùng 3 LSI đi kèm.", vm.Notice);
    }

    [Fact]
    public async Task Deleting_a_single_selected_keyword_also_deletes_its_lsi()
    {
        var keyword = _service.Add("đèn ngủ", 100);
        _service.AddLsi(keyword.Id, "ánh sáng vàng");
        var vm = await LoadedAsync();
        vm.Selected = Row(vm, "đèn ngủ");

        Assert.True(vm.DeleteCommand.CanExecute(null));
        Assert.Equal("Đã chọn 1 từ khóa", vm.SelectionText);
        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal("Xóa 1 từ khóa đã chọn và toàn bộ 1 LSI đi kèm?", Assert.Single(_dialogs.Confirmations));
        Assert.Equal([keyword.Id], Assert.Single(_service.Deleted));
        Assert.Empty(_service.LsiByKeyword);
        Assert.Equal("Đã xóa 1 từ khóa cùng 1 LSI đi kèm.", vm.Notice);
    }

    [Fact]
    public async Task Bulk_selection_keeps_multiple_rows_separate_from_the_detail_selection()
    {
        _service.Add("đèn ngủ", 100);
        _service.Add("đèn bàn", 50);
        var vm = await LoadedAsync();
        var first = Row(vm, "đèn ngủ");
        var second = Row(vm, "đèn bàn");
        vm.Selected = first;

        vm.SetSelectedRows([first, second]);

        Assert.Same(first, vm.Selected);
        Assert.True(first.IsBulkSelected);
        Assert.True(second.IsBulkSelected);
        Assert.Equal("Đã chọn 2 từ khóa", vm.SelectionText);
        Assert.True(vm.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Assign_and_unassign_selected_rows()
    {
        var group = _service.AddGroup("đèn");
        _service.Add("đèn ngủ", 100, group.Id);
        var vm = await LoadedAsync();
        vm.SetSelectedRows([Row(vm, "đèn ngủ")]);

        vm.AssignGroupName = "phòng ngủ";
        await vm.AssignCommand.ExecuteAsync(null);
        Assert.Equal("phòng ngủ", _service.Assigned.Single().Group);
        Assert.Contains(vm.GroupFilters, g => g.Group?.Name == "phòng ngủ");

        vm.SelectedGroup = vm.GroupFilters.Single(g => g.Group?.Id == group.Id);
        vm.SetSelectedRows([Row(vm, "đèn ngủ")]);
        await vm.UnassignCommand.ExecuteAsync(null);
        Assert.Equal(group.Id, _service.Unassigned.Single().GroupId);
        Assert.Empty(vm.VisibleRows);
    }

    [Fact]
    public async Task Generate_lsi_preview_unticks_saved_and_saves_ticked_only()
    {
        var keyword = _service.Add("đèn ngủ", 100);
        _service.AddLsi(keyword.Id, "gỗ óc chó");
        _service.AiModels.Add(Gemini);
        _service.Generated = [new("gỗ óc chó", 50, true), new("ánh sáng vàng", 880, false), new("cho bé", null, false)];
        var vm = await LoadedAsync();
        vm.Selected = Row(vm, "đèn ngủ");
        await vm.Detail;

        await vm.GenerateLsiCommand.ExecuteAsync(null);

        Assert.Equal([(false, false), (true, true), (true, true)], vm.LsiCandidates.Select(c => (c.IsChecked, c.IsEnabled)));
        vm.LsiCandidates[2].IsChecked = false;
        await vm.SaveLsiCommand.ExecuteAsync(null);

        var (id, chosen, source) = Assert.Single(_service.SavedLsi);
        Assert.Equal((keyword.Id, LsiSource.Ai), (id, source));
        Assert.Equal(["ánh sáng vàng"], chosen.Select(c => c.Text));
        Assert.Empty(vm.LsiCandidates);
        Assert.Equal(["gỗ óc chó", "ánh sáng vàng"], vm.Lsi.Select(l => l.Text));
        Assert.Equal(2, Row(vm, "đèn ngủ").LsiCount);
    }

    [Fact]
    public async Task Manual_lsi_is_added_and_deleted()
    {
        var keyword = _service.Add("đèn ngủ", 100);
        var vm = await LoadedAsync();
        vm.Selected = Row(vm, "đèn ngủ");
        await vm.Detail;

        vm.ManualLsiText = "  gỗ thông ";
        await vm.AddManualLsiCommand.ExecuteAsync(null);
        Assert.Equal(("gỗ thông", LsiSource.Manual), (_service.SavedLsi.Single().Chosen.Single().Text, _service.SavedLsi.Single().Source));
        Assert.Equal("", vm.ManualLsiText);

        await vm.DeleteLsiCommand.ExecuteAsync(vm.Lsi.Single());
        Assert.Empty(vm.Lsi);
        Assert.Equal(0, Row(vm, "đèn ngủ").LsiCount);
        Assert.Equal(keyword.Id, vm.Selected!.Id);
    }

    [Fact]
    public async Task Ai_selector_defaults_to_default_model_and_hides_with_one()
    {
        _service.AiModels.AddRange([Gemini, Claude]);
        var vm = await LoadedAsync();

        Assert.Same(Claude, vm.SelectedAiModel);
        Assert.True(vm.ShowAiSelector);

        _service.AiModels.Remove(Claude);
        var single = await LoadedAsync();
        Assert.Same(Gemini, single.SelectedAiModel);
        Assert.False(single.ShowAiSelector);

        _service.AiModels.Clear();
        var none = await LoadedAsync();
        _service.Add("đèn", 1);
        await none.LoadCommand.ExecuteAsync(null);
        none.Selected = none.Rows[0];
        Assert.False(none.HasAiModels);
        Assert.False(none.GenerateLsiCommand.CanExecute(null));
    }

    [Fact]
    public async Task Generate_uses_selected_ai_model()
    {
        _service.AiModels.AddRange([Gemini, Claude]);
        var keyword = _service.Add("đèn ngủ", 100);
        var vm = await LoadedAsync();
        vm.Selected = Row(vm, "đèn ngủ");
        await vm.Detail;
        vm.SelectedAiModel = Gemini;

        await vm.GenerateLsiCommand.ExecuteAsync(null);
        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal((keyword.Id, Gemini), Assert.Single(_service.GenerateCalls));
        Assert.Same(Gemini, vm.SelectedAiModel);
    }

    [Fact]
    public async Task Refresh_can_be_cancelled_and_reenables_commands()
    {
        _service.Add("đèn ngủ", 100);
        _service.RefreshGate = new TaskCompletionSource();
        var vm = await LoadedAsync();
        vm.SetSelectedRows([Row(vm, "đèn ngủ")]);

        var refresh = vm.RefreshMetricsCommand.ExecuteAsync(null);
        Assert.True(vm.IsRefreshing);
        Assert.False(vm.DeleteCommand.CanExecute(null));
        vm.CancelRefreshCommand.Execute(null);
        await refresh;

        Assert.False(vm.IsRefreshing);
        Assert.True(vm.DeleteCommand.CanExecute(null));
        Assert.True(vm.RefreshMetricsCommand.CanExecute(null));
        Assert.Equal("Đã hủy cập nhật số liệu.", vm.Notice);
    }

    [Fact]
    public async Task Lsi_error_shows_inline_message_with_settings_link()
    {
        _service.AiModels.Add(Gemini);
        _service.Add("đèn ngủ", 100);
        _service.GenerateError = new KeywordSourceException("Gemini từ chối yêu cầu (HTTP 401): API key not valid");
        int? openedTab = null;
        var vm = await LoadedAsync();
        vm.SettingsOpener = tab => openedTab = tab;
        vm.Selected = Row(vm, "đèn ngủ");
        await vm.Detail;

        await vm.GenerateLsiCommand.ExecuteAsync(null);

        Assert.Equal("Gemini từ chối yêu cầu (HTTP 401): API key not valid", vm.ErrorMessage);
        Assert.Equal("Gemini từ chối yêu cầu (HTTP 401): API key not valid", Assert.Single(_dialogs.Errors));
        vm.OpenSettingsCommand.Execute(null);
        Assert.Equal(SettingsViewModel.AiTab, openedTab);
    }

    [Fact]
    public async Task Toolbar_refresh_sends_every_visible_row_without_needing_a_selection()
    {
        _service.Add("đèn ngủ", 100);
        _service.Add("đèn bàn", 50);
        _service.Add("ghế gỗ", 10);
        var vm = await LoadedAsync();
        vm.SearchText = "đèn";
        _service.StaleResult = new RefreshResult(1, 1);

        Assert.False(vm.HasSelection);
        Assert.True(vm.RefreshVisibleMetricsCommand.CanExecute(null));
        await vm.RefreshVisibleMetricsCommand.ExecuteAsync(null);

        var sent = Assert.Single(_service.StaleRefreshed);
        Assert.Equal([Row(vm, "đèn ngủ").Id, Row(vm, "đèn bàn").Id], sent.Order());
        Assert.Empty(_service.Refreshed);
        Assert.Equal("Đã cập nhật số liệu 1 từ khóa · bỏ qua 1 từ đã cập nhật trong 30 ngày qua.", vm.Notice);
        Assert.False(vm.IsRefreshing);
    }

    [Fact]
    public async Task Toolbar_refresh_says_nothing_was_needed_when_all_rows_are_fresh()
    {
        _service.Add("đèn ngủ", 100);
        _service.StaleResult = new RefreshResult(0, 1);
        var vm = await LoadedAsync();

        await vm.RefreshVisibleMetricsCommand.ExecuteAsync(null);

        Assert.Equal("Các từ khóa đang hiện đều đã cập nhật trong 30 ngày qua, không cần tra lại.", vm.Notice);
    }

    [Fact]
    public async Task Toolbar_refresh_is_disabled_without_visible_rows_and_while_refreshing()
    {
        _service.Add("đèn ngủ", 100);
        _service.RefreshGate = new TaskCompletionSource();
        var vm = await LoadedAsync();

        var refresh = vm.RefreshVisibleMetricsCommand.ExecuteAsync(null);
        Assert.True(vm.IsRefreshing);
        Assert.False(vm.RefreshVisibleMetricsCommand.CanExecute(null));
        Assert.Equal("Đang cập nhật 0/1…", vm.RefreshProgressText);
        vm.CancelRefreshCommand.Execute(null);
        await refresh;
        Assert.Equal("Đã hủy cập nhật số liệu.", vm.Notice);

        vm.SearchText = "không khớp";
        Assert.False(vm.RefreshVisibleMetricsCommand.CanExecute(null));
    }

    [Fact]
    public async Task Refresh_error_points_to_google_settings()
    {
        _service.Add("đèn ngủ", 100);
        _service.RefreshError = new KeywordSourceException("Chưa chọn tài khoản Google Ads. Vào Cài đặt → Google để chọn.");
        int? openedTab = null;
        var vm = await LoadedAsync();
        vm.SettingsOpener = tab => openedTab = tab;
        vm.SetSelectedRows([Row(vm, "đèn ngủ")]);

        await vm.RefreshMetricsCommand.ExecuteAsync(null);
        vm.OpenSettingsCommand.Execute(null);

        Assert.StartsWith("Chưa chọn tài khoản Google Ads", vm.ErrorMessage);
        Assert.Equal(SettingsViewModel.GoogleServicesTab, openedTab);
    }

    [Fact]
    public async Task Detail_group_chips_add_and_remove()
    {
        var group = _service.AddGroup("đèn");
        _service.Add("đèn ngủ", 100, group.Id);
        var vm = await LoadedAsync();
        vm.Selected = Row(vm, "đèn ngủ");
        await vm.Detail;
        Assert.Equal(["đèn"], vm.SelectedGroups.Select(g => g.Name));

        vm.NewGroupName = "quà tặng";
        await vm.AddGroupToSelectedCommand.ExecuteAsync(null);
        Assert.Equal(["đèn", "quà tặng"], vm.SelectedGroups.Select(g => g.Name));

        await vm.RemoveGroupFromSelectedCommand.ExecuteAsync(vm.SelectedGroups[0]);
        Assert.Equal(["quà tặng"], vm.SelectedGroups.Select(g => g.Name));
    }

    [Fact]
    public async Task Deleting_a_group_keeps_its_keywords()
    {
        var group = _service.AddGroup("đèn");
        _service.Add("đèn ngủ", 100, group.Id);
        var vm = await LoadedAsync();

        await vm.DeleteGroupCommand.ExecuteAsync(vm.GroupFilters.Single(g => g.Group?.Id == group.Id).Group);

        Assert.Equal("Xóa nhóm \"đèn\"? Từ khóa không bị xóa.", Assert.Single(_dialogs.Confirmations));
        Assert.DoesNotContain(vm.GroupFilters, g => g.Group?.Id == group.Id);
        Assert.Single(vm.Rows);
    }

    [Fact]
    public async Task Saving_the_import_panel_reloads_highlights_and_reports()
    {
        _service.Add("cũ", 1);
        _service.ManualPreview = _ => new ImportPreview(
            [new KeywordCandidate("mới", KeywordMetrics.Empty, CandidateStatus.New, null, null)], null, null);
        var vm = await LoadedAsync();
        await vm.OpenImportCommand.ExecuteAsync(null);
        Assert.True(vm.Import.IsOpen);
        vm.Import.ManualText = "mới";
        await vm.Import.PreviewCommand.ExecuteAsync(null);

        await vm.Import.SaveCommand.ExecuteAsync(null);
        await vm.Reloading;

        Assert.True(Row(vm, "mới").IsHighlighted);
        Assert.Equal("Đã thêm 1 từ khóa.", vm.Notice);
    }

    [Fact]
    public async Task Saving_reports_preview_rows_already_in_the_bank_and_scrolls_to_the_first_new_row()
    {
        _service.Add("cũ", 1);
        _service.ManualPreview = _ => new ImportPreview(
            [
                new KeywordCandidate("mới ít", KeywordMetrics.Empty with { AvgMonthlySearches = 5 }, CandidateStatus.New, null, null),
                new KeywordCandidate("mới nhiều", KeywordMetrics.Empty with { AvgMonthlySearches = 900 }, CandidateStatus.New, null, null),
                new KeywordCandidate("cũ", KeywordMetrics.Empty, CandidateStatus.Existing, null, null),
            ],
            null,
            null);
        var vm = await LoadedAsync();
        await vm.OpenImportCommand.ExecuteAsync(null);
        vm.Import.ManualText = "x";
        await vm.Import.PreviewCommand.ExecuteAsync(null);

        await vm.Import.SaveCommand.ExecuteAsync(null);
        await vm.Reloading;

        Assert.Equal("Đã thêm 2 từ khóa · bỏ qua 1 từ đã có.", vm.Notice);
        Assert.Same(Row(vm, "mới nhiều"), vm.ScrollTarget);
    }

    [Fact]
    public void Bid_range_is_shown_in_account_currency_units()
    {
        var both = new KeywordRowViewModel(Dto("a", new KeywordMetrics(10, null, null, 1_500_000_000, 12_000_000_000)));
        var low = new KeywordRowViewModel(Dto("b", new KeywordMetrics(10, null, null, 800_000_000, null)));
        var none = new KeywordRowViewModel(Dto("c", KeywordMetrics.Empty));

        Assert.Equal("1.500 – 12.000", both.BidText);
        Assert.Equal("từ 800", low.BidText);
        Assert.Equal("—", none.BidText);
    }

    private static KeywordDto Dto(string text, KeywordMetrics metrics) =>
        new(1, text, metrics, KeywordSource.GoogleAds, null, 0, []);

    [Fact]
    public async Task Highlight_marks_newly_imported_rows()
    {
        var old = _service.Add("cũ", 1);
        var vm = await LoadedAsync();
        var added = _service.Add("mới", 2);

        await vm.ReloadAndHighlightAsync([added.Id]);

        Assert.True(Row(vm, "mới").IsHighlighted);
        Assert.False(Row(vm, "cũ").IsHighlighted);
        Assert.NotEqual(old.Id, added.Id);
    }

    private static AiFilterLot Lot(int number, int total, int start, params KeywordVerdict[] verdicts) => new(number, total, start, verdicts, null);

    /// <summary>Kho 5 từ, sắp theo lượng tìm kiếm: đèn ngủ, @@đèn, asdkjh, đèn xe máy, bàn gỗ.</summary>
    private async Task<KeywordsViewModel> BankAsync()
    {
        _service.Add("đèn ngủ", 500);
        _service.Add("@@đèn", 400);
        _service.Add("asdkjh", 300);
        _service.Add("đèn xe máy", 200);
        _service.Add("bàn gỗ", 100);
        return await LoadedAsync();
    }

    [Fact]
    public async Task Filtering_the_bank_runs_regex_then_ai_and_ticks_rejected_words_without_deleting()
    {
        _service.AiModels.Add(Claude);
        var vm = await BankAsync();
        vm.ToggleFilterCommand.Execute(null);
        Assert.True(vm.IsFilterOpen);
        Assert.Equal("Sẽ kiểm tra 5 từ đang hiện, tối đa 1 lần gọi AI.", vm.FilterScopeText);
        vm.SetSelectedRows([Row(vm, "bàn gỗ")]);
        vm.FilterTopic = " đèn trang trí ";
        _service.FilterLots.Add(Lot(1, 1, 0, KeywordVerdict.Keep, KeywordVerdict.Junk, KeywordVerdict.OffTopic, KeywordVerdict.Unchecked));

        await vm.FilterKeywordsCommand.ExecuteAsync(null);

        var call = Assert.Single(_service.FilterCalls);
        Assert.Equal(["đèn ngủ", "asdkjh", "đèn xe máy", "bàn gỗ"], call.Keywords);
        Assert.Equal(("đèn trang trí", Claude), (call.Topic, call.Model));
        Assert.True(vm.ShowRejectedOnly);
        Assert.True(vm.HasFilterResults);
        Assert.Equal(
            [("@@đèn", "Ký tự lạ", true), ("asdkjh", "AI: từ rác", true), ("đèn xe máy", "AI: lạc chủ đề", true)],
            vm.VisibleRows.Select(r => (r.Text, r.FilterText, r.IsBulkSelected)));
        Assert.False(Row(vm, "bàn gỗ").IsBulkSelected);
        Assert.Equal("AI chưa kiểm tra", Row(vm, "bàn gỗ").FilterText);
        Assert.Equal("Đã chọn 3 từ khóa", vm.SelectionText);
        Assert.Equal(
            "Đã lọc 5 từ khóa: 1 ký tự lạ, 1 từ rác, 1 lạc chủ đề. Các từ này đã được tick; bỏ tick từ muốn giữ rồi bấm Xóa đã chọn.", vm.Notice);
        Assert.Equal("AI chưa kiểm tra 1 từ: AI bỏ sót khi trả lời.", vm.ErrorMessage);
        Assert.Empty(_service.Deleted);
        Assert.Equal(5, _service.Keywords.Count);
    }

    [Fact]
    public async Task Deleting_the_rejected_words_returns_to_the_full_list()
    {
        var vm = await BankAsync();
        await vm.FilterKeywordsCommand.ExecuteAsync(null);
        Assert.Equal(["@@đèn"], vm.VisibleRows.Select(r => r.Text));

        await vm.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(4, vm.VisibleRows.Count);
        Assert.False(vm.ShowRejectedOnly);
        Assert.False(vm.HasFilterResults);
    }

    [Fact]
    public async Task Without_ai_only_the_regex_runs_and_nothing_found_is_said()
    {
        _service.Add("đèn ngủ", 1);
        var vm = await LoadedAsync();
        Assert.Equal("Sẽ kiểm tra 1 từ đang hiện.", vm.FilterScopeText);

        await vm.FilterKeywordsCommand.ExecuteAsync(null);

        Assert.Empty(_service.FilterCalls);
        Assert.Equal("Đã lọc 1 từ khóa, không có từ nào bị loại.", vm.Notice);
        Assert.False(vm.ShowRejectedOnly);
        Assert.Single(vm.VisibleRows);
    }

    [Fact]
    public async Task Only_visible_rows_are_filtered_and_a_new_run_starts_clean()
    {
        var vm = await BankAsync();
        await vm.FilterKeywordsCommand.ExecuteAsync(null);
        _service.AiModels.Add(Claude);
        vm.RefreshAiModels();
        vm.SearchText = "đèn";
        Assert.Equal("Sẽ kiểm tra 3 từ đang hiện, tối đa 1 lần gọi AI.", vm.FilterScopeText);
        _service.FilterLots.Add(Lot(1, 1, 0, KeywordVerdict.Junk, KeywordVerdict.Keep));

        await vm.FilterKeywordsCommand.ExecuteAsync(null);

        Assert.Equal(["đèn ngủ", "đèn xe máy"], Assert.Single(_service.FilterCalls).Keywords);
        Assert.Equal(["đèn ngủ", "@@đèn"], vm.VisibleRows.Select(r => r.Text));
    }

    [Fact]
    public async Task Clearing_the_results_unticks_and_shows_everything()
    {
        var vm = await BankAsync();
        await vm.FilterKeywordsCommand.ExecuteAsync(null);

        vm.ClearFilterResultsCommand.Execute(null);

        Assert.Equal(5, vm.VisibleRows.Count);
        Assert.False(vm.HasFilterResults);
        Assert.False(vm.HasSelection);
        Assert.All(vm.Rows, r => Assert.Equal((false, false, ""), (r.IsBulkSelected, r.IsRejected, r.FilterText)));
    }

    [Fact]
    public async Task Cancelling_keeps_what_was_found_and_ai_errors_show_at_once()
    {
        _service.AiModels.Add(Claude);
        var vm = await BankAsync();
        _service.FilterLots.Add(new AiFilterLot(1, 2, 0, [KeywordVerdict.Unchecked], "Claude lỗi 401"));
        _service.FilterLots.Add(Lot(2, 2, 1, KeywordVerdict.Junk));
        _service.FilterGate = new TaskCompletionSource();

        var running = vm.FilterKeywordsCommand.ExecuteAsync(null);
        Assert.Equal("Đang lọc bằng AI… lô 2/2", vm.RefreshProgressText);
        Assert.Equal(("Claude lỗi 401", (int?)SettingsViewModel.AiTab), (vm.ErrorMessage, vm.ErrorSettingsTab));
        Assert.True(vm.IsRefreshing);
        Assert.False(vm.FilterKeywordsCommand.CanExecute(null));
        Assert.False(vm.DeleteCommand.CanExecute(null));
        vm.CancelRefreshCommand.Execute(null);
        await running;

        Assert.False(vm.IsRefreshing);
        Assert.Equal(["@@đèn"], vm.VisibleRows.Select(r => r.Text));
        Assert.StartsWith("Đã hủy lọc giữa chừng: 1 ký tự lạ.", vm.Notice);
        Assert.Equal("AI chưa kiểm tra 1 từ: Claude lỗi 401", vm.ErrorMessage);
        Assert.Single(_dialogs.Errors);
    }

    [Fact]
    public async Task Filter_is_disabled_for_an_empty_bank() => Assert.False((await LoadedAsync()).FilterKeywordsCommand.CanExecute(null));
}
