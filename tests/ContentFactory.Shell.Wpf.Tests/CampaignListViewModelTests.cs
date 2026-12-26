using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Keywords.Application;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class CampaignListViewModelTests
{
    private readonly FakeCampaignService _service = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly CampaignEditorViewModel _editor;
    private readonly CampaignListViewModel _list;

    public CampaignListViewModelTests()
    {
        _editor = EditorVm.Create(_service, _dialogs);
        _list = new CampaignListViewModel(_service, _editor, _dialogs, EditorVm.NoWriting());
    }

    [Fact]
    public async Task Load_fills_items()
    {
        _service.Seed("A");
        _service.Seed("B");

        await _list.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["B", "A"], _list.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Search_matches_name_case_insensitively()
    {
        _service.Seed("Đèn ngủ");
        _service.Seed("Bàn gỗ");
        await _list.LoadCommand.ExecuteAsync(null);

        _list.SearchText = "đèn";

        Assert.Equal(["Đèn ngủ"], _list.VisibleItems.Select(i => i.Name));
        _list.SearchText = "  ";
        Assert.Equal(2, _list.VisibleItems.Count);
    }

    [Fact]
    public async Task Search_ignores_vietnamese_diacritics()
    {
        _service.Seed("Đèn ngủ");
        _service.Seed("Việt Nam");
        _service.Seed("Bàn gỗ");
        await _list.LoadCommand.ExecuteAsync(null);

        _list.SearchText = "den";
        Assert.Equal(["Đèn ngủ"], _list.VisibleItems.Select(i => i.Name));
        _list.SearchText = "VIET";
        Assert.Equal(["Việt Nam"], _list.VisibleItems.Select(i => i.Name));
    }

    [Fact]
    public async Task State_filter_keeps_only_that_state()
    {
        _service.Seed("A");
        _service.Seed("B", CampaignState.Ready);
        await _list.LoadCommand.ExecuteAsync(null);

        _list.StateFilter = CampaignState.Ready;

        Assert.Equal(["B"], _list.VisibleItems.Select(i => i.Name));
        Assert.Equal((CampaignState?)null, _list.StateFilterOptions[0].Key);
        Assert.Equal("Tất cả trạng thái", _list.StateFilterOptions[0].Value);
        Assert.Equal(7, _list.StateFilterOptions.Count);
    }

    [Fact]
    public async Task Filter_is_reapplied_after_reload()
    {
        _service.Seed("Đèn ngủ");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SearchText = "đèn";
        _list.NewCommand.Execute(null);
        _editor.Name = "Bàn mới";

        await _editor.SaveCommand.ExecuteAsync(null);
        await _list.RefreshAfterSaveCommand.ExecutionTask!;

        Assert.Equal(2, _list.Items.Count);
        Assert.Equal(["Đèn ngủ"], _list.VisibleItems.Select(i => i.Name));
    }

    [Fact]
    public async Task No_match_is_reported_only_when_campaigns_exist()
    {
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SearchText = "x";
        Assert.False(_list.HasAnyCampaign);
        Assert.False(_list.HasNoMatch);

        _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);

        Assert.True(_list.HasAnyCampaign);
        Assert.True(_list.HasNoMatch);
    }

    [Fact]
    public async Task Delete_is_disabled_when_the_filter_hides_the_selected_campaign()
    {
        _service.Seed("Đèn");
        _service.Seed("Bàn");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items.Single(i => i.Name == "Bàn");
        Assert.True(_list.DeleteCommand.CanExecute(null));

        _list.SearchText = "đèn";

        Assert.False(_list.DeleteCommand.CanExecute(null));
        _list.SearchText = string.Empty;
        Assert.True(_list.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task An_older_list_load_finishing_last_does_not_overwrite_a_newer_one()
    {
        _service.Seed("A");
        var slow = new TaskCompletionSource();
        _service.ListGates.Enqueue(slow);
        var older = _list.LoadCommand.ExecuteAsync(null);
        _service.Seed("B");

        await _list.RefreshAfterSaveCommand.ExecuteAsync(Guid.Empty);
        slow.SetResult();
        await older;

        Assert.Equal(2, _list.Items.Count);
        Assert.Equal(2, _list.VisibleItems.Count);
    }

    [Fact]
    public async Task Selecting_an_item_loads_it_into_the_editor()
    {
        var dto = _service.Seed("A", CampaignState.Draft, "x");
        await _list.LoadCommand.ExecuteAsync(null);

        _list.SelectedItem = _list.Items[0];
        await _list.LoadSelectedCommand.ExecutionTask!;

        Assert.Equal(dto.Id, _editor.CampaignId);
        Assert.Equal(["x"], _editor.Topics.Select(t => t.Text));
    }

    [Fact]
    public async Task New_clears_selection_and_starts_new_form()
    {
        _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];
        await _list.LoadSelectedCommand.ExecutionTask!;

        _list.NewCommand.Execute(null);

        Assert.Null(_list.SelectedItem);
        Assert.True(_editor.IsNew);
    }

    [Fact]
    public async Task Saving_in_editor_reloads_list_and_selects_saved_campaign()
    {
        await _list.LoadCommand.ExecuteAsync(null);
        _list.NewCommand.Execute(null);
        _editor.Name = "Mới";

        await _editor.SaveCommand.ExecuteAsync(null);
        await _list.RefreshAfterSaveCommand.ExecutionTask!;

        Assert.Equal(["Mới"], _list.Items.Select(i => i.Name));
        Assert.Equal(_editor.CampaignId, _list.SelectedItem?.Id);
    }

    [Fact]
    public async Task Reload_refreshes_the_open_editor()
    {
        var dto = _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];
        await _list.LoadSelectedCommand.ExecutionTask!;
        _service.SimulateExternalChange(dto.Id, "Mới hơn");

        await _list.ReloadCommand.ExecuteAsync(null);

        Assert.Equal("Mới hơn", _editor.Name);
        Assert.Equal("Mới hơn", _list.Items[0].Name);
    }

    [Fact]
    public async Task Reload_with_unsaved_edits_asks_before_discarding()
    {
        var dto = _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];
        await _list.LoadSelectedCommand.ExecutionTask!;
        _editor.Name = "Đang gõ";
        _service.SimulateExternalChange(dto.Id, "Mới hơn");
        _dialogs.ConfirmAnswer = false;

        await _list.ReloadCommand.ExecuteAsync(null);

        Assert.Equal("Đang gõ", _editor.Name);
        Assert.Single(_dialogs.Confirmations);
    }

    [Fact]
    public async Task Delete_declined_does_not_call_service()
    {
        _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];
        _dialogs.ConfirmAnswer = false;

        await _list.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(["Xóa chiến dịch \"A\"?"], _dialogs.Confirmations);
        Assert.DoesNotContain("DeleteAsync", _service.Calls);
    }

    [Fact]
    public async Task Delete_confirmed_removes_item()
    {
        _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];

        await _list.DeleteCommand.ExecuteAsync(null);

        Assert.Empty(_list.Items);
        Assert.Null(_editor.CampaignId);
    }

    [Fact]
    public async Task Delete_failure_shows_error()
    {
        _service.Seed("A");
        await _list.LoadCommand.ExecuteAsync(null);
        _list.SelectedItem = _list.Items[0];
        _service.NextError = new Error("Campaign.CannotDelete", "Không xóa được.");

        await _list.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(["Không xóa được."], _dialogs.Errors);
        Assert.Single(_list.Items);
    }

    [Fact]
    public async Task Delete_is_disabled_for_ready_campaign()
    {
        _service.Seed("A", CampaignState.Ready, "x");
        await _list.LoadCommand.ExecuteAsync(null);

        _list.SelectedItem = _list.Items[0];

        Assert.False(_list.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public async Task Main_view_model_does_not_load_when_database_not_configured()
    {
        var main = Main(new ScriptedMigrator(ScriptedMigrator.NotConfigured));

        await main.InitializeAsync();

        Assert.False(main.IsDatabaseReady);
        Assert.Contains("Chưa cấu hình cơ sở dữ liệu", main.DatabaseMessage);
        Assert.False(main.RetryCommand.CanExecute(null));
        Assert.DoesNotContain("ListAsync", _service.Calls);
    }

    [Fact]
    public async Task Main_view_model_loads_when_database_ready()
    {
        _service.Seed("A");
        var main = Main(new ScriptedMigrator(Result.Success()));

        await main.InitializeAsync();

        Assert.True(main.IsDatabaseReady);
        Assert.Single(_list.Items);
    }

    [Fact]
    public async Task Connecting_runs_off_the_calling_thread_and_shows_progress()
    {
        var migrator = new ScriptedMigrator(Result.Success());
        migrator.Gate.Reset();
        var main = Main(migrator);

        var init = main.InitializeAsync();

        Assert.False(init.IsCompleted);
        Assert.Equal("Đang kết nối cơ sở dữ liệu…", main.DatabaseMessage);
        migrator.Gate.Set();
        await init;
        Assert.True(main.IsDatabaseReady);
    }

    [Fact]
    public async Task Failed_connection_can_be_retried()
    {
        var migrator = new ScriptedMigrator(Result.Failure(new Error("Database.MigrationFailed", "Connect Timeout expired.")), Result.Success());
        var main = Main(migrator);

        await main.InitializeAsync();
        Assert.False(main.IsDatabaseReady);
        Assert.Contains("Connect Timeout expired.", main.DatabaseMessage);
        Assert.True(main.RetryCommand.CanExecute(null));

        await main.RetryCommand.ExecuteAsync(null);

        Assert.True(main.IsDatabaseReady);
        Assert.Equal(2, migrator.Calls);
    }

    [Fact]
    public async Task Saving_database_settings_reconnects()
    {
        var migrator = new ScriptedMigrator(ScriptedMigrator.NotConfigured, Result.Success());
        var main = Main(migrator);
        await main.InitializeAsync();

        main.ShowSettingsCommand.Execute(0);
        main.Settings!.Database.SaveCommand.Execute(null);
        await main.Connection;

        Assert.True(main.IsDatabaseReady);
        Assert.Equal(2, migrator.Calls);
        Assert.Equal(AppPage.Settings, main.Page);
    }

    [Fact]
    public async Task Opening_settings_creates_fresh_settings_without_reconnecting()
    {
        var migrator = new ScriptedMigrator(Result.Success());
        var main = Main(migrator);
        await main.InitializeAsync();

        main.ShowSettingsCommand.Execute(0);
        var first = main.Settings;
        main.ShowCampaignsCommand.Execute(null);
        main.ShowSettingsCommand.Execute(0);

        Assert.NotNull(first);
        Assert.NotSame(first, main.Settings);
        Assert.Equal(1, migrator.Calls);
    }

    [Fact]
    public async Task Saving_database_settings_clears_the_open_campaign_and_its_selection()
    {
        _service.Seed("A");
        var main = Main(new ScriptedMigrator(Result.Success(), Result.Success()));
        await main.InitializeAsync();
        _list.SelectedItem = _list.Items[0];
        await _list.LoadSelectedCommand.ExecutionTask!;

        main.ShowSettingsCommand.Execute(0);
        main.Settings!.Database.SaveCommand.Execute(null);
        await main.Connection;

        Assert.Null(_list.SelectedItem);
        Assert.False(_editor.IsOpen);
    }

    [Fact]
    public async Task Opening_settings_again_keeps_unsaved_settings()
    {
        var main = Main(new ScriptedMigrator(Result.Success()));
        await main.InitializeAsync();
        main.ShowSettingsCommand.Execute(0);
        var page = main.Settings!;
        page.Database.Server = "typed-but-not-saved";

        main.ShowSettingsCommand.Execute(1);

        Assert.Same(page, main.Settings);
        Assert.Equal(1, page.SelectedTab);
        Assert.Equal("typed-but-not-saved", page.Database.Server);
    }

    [Fact]
    public async Task Opening_settings_selects_the_requested_tab()
    {
        var main = Main(new ScriptedMigrator(Result.Success()));
        await main.InitializeAsync();

        main.ShowSettingsCommand.Execute(1);

        Assert.Equal(AppPage.Settings, main.Page);
        Assert.Equal(1, main.Settings!.SelectedTab);
    }

    [Fact]
    public async Task Leaving_settings_without_saving_does_not_reconnect()
    {
        var migrator = new ScriptedMigrator(Result.Success());
        var main = Main(migrator);
        await main.InitializeAsync();

        main.ShowSettingsCommand.Execute(0);
        main.ShowCampaignsCommand.Execute(null);

        Assert.Equal(1, migrator.Calls);
        Assert.True(main.IsDatabaseReady);
        Assert.Equal(AppPage.Campaigns, main.Page);
        Assert.Null(main.Settings);
    }

    [Fact]
    public async Task Saving_a_page_left_behind_does_not_reconnect()
    {
        var migrator = new ScriptedMigrator(Result.Success(), Result.Success());
        var main = Main(migrator);
        await main.InitializeAsync();
        main.ShowSettingsCommand.Execute(0);
        var old = main.Settings!;
        main.ShowCampaignsCommand.Execute(null);

        old.Database.SaveCommand.Execute(null);
        await main.Connection;

        Assert.Equal(1, migrator.Calls);
    }

    [Fact]
    public async Task A_slower_earlier_connection_attempt_cannot_overwrite_a_newer_one()
    {
        var slowOld = new ManualResetEventSlim(false);
        var migrator = new StepMigrator((slowOld, Result.Failure(new Error("Database.MigrationFailed", "old host timeout"))), (null, Result.Success()));
        var main = Main(migrator);
        var first = main.InitializeAsync();

        // Both attempts run on pool threads; make sure the first one has taken the slow step before the second starts.
        Assert.True(SpinWait.SpinUntil(() => migrator.Calls >= 1, TimeSpan.FromSeconds(5)));

        main.ShowSettingsCommand.Execute(0);
        main.Settings!.Database.SaveCommand.Execute(null);
        await main.Connection;
        Assert.True(main.IsDatabaseReady);
        slowOld.Set();
        await first;

        Assert.True(main.IsDatabaseReady);
        Assert.DoesNotContain("old host timeout", main.DatabaseMessage);
    }

    [Fact]
    public async Task Reconnecting_hides_the_campaign_screen_until_ready()
    {
        var gate = new ManualResetEventSlim(true);
        var main = Main(new StepMigrator((null, Result.Success()), (gate, Result.Success())));
        await main.InitializeAsync();
        Assert.True(main.IsDatabaseReady);
        gate.Reset();

        main.ShowSettingsCommand.Execute(0);
        main.Settings!.Database.SaveCommand.Execute(null);

        Assert.False(main.IsDatabaseReady);
        Assert.Equal("Đang kết nối cơ sở dữ liệu…", main.DatabaseMessage);
        gate.Set();
        await main.Connection;
        Assert.True(main.IsDatabaseReady);
    }

    [Fact]
    public void Coming_soon_pages_are_listed_in_order()
    {
        var main = Main(new ScriptedMigrator(Result.Success()));

        Assert.Equal(["Xuất bản"], main.ComingSoon.Select(n => n.Title));
    }

    /// <summary>Each call takes the next step; a step with a gate blocks until it is set.</summary>
    private sealed class StepMigrator(params (ManualResetEventSlim? Gate, Result Result)[] steps) : IDatabaseMigrator
    {
        private int _next = -1;

        public int Calls => Volatile.Read(ref _next) + 1;

        public Result Migrate()
        {
            var step = steps[Interlocked.Increment(ref _next)];
            step.Gate?.Wait(TimeSpan.FromSeconds(10));
            return step.Result;
        }
    }

    private readonly FakeKeywordService _keywords = new();

    private MainViewModel Main(IDatabaseMigrator migrator) =>
        new(_list, CrawlerVm.Create(new FakeCrawler(), _service, _dialogs), new KeywordsViewModel(_keywords, _dialogs),
            new WritingStylesViewModel(new FakeWritingStyleService(), _dialogs, EditorVm.NoReview()), EditorVm.Facts(), EditorVm.Templates(),
            new DatabaseStartup(migrator, new FakeSettingsService()), NewSettings);

    [Fact]
    public async Task Database_ready_loads_the_keyword_bank()
    {
        _keywords.Add("đèn ngủ", 100);
        var main = Main(new ScriptedMigrator(Result.Success()));

        await main.InitializeAsync();

        Assert.Single(main.Keywords.Rows);
    }

    [Fact]
    public async Task Without_a_database_the_app_is_locked_to_database_settings()
    {
        _keywords.Add("đèn ngủ", 100);
        var main = Main(new ScriptedMigrator(ScriptedMigrator.NotConfigured));

        await main.InitializeAsync();

        Assert.True(main.IsLocked);
        Assert.Equal(AppPage.Settings, main.Page);
        Assert.Equal(SettingsViewModel.DatabaseTab, main.Settings!.SelectedTab);
        Assert.False(main.ShowCampaignsCommand.CanExecute(null));
        Assert.False(main.ShowKeywordsCommand.CanExecute(null));
        Assert.False(main.ShowCrawlerCommand.CanExecute(null));

        // Kể cả khi gọi thẳng (không qua nút) cũng không rời được Cài đặt, và tab khác không mở được.
        main.ShowKeywordsCommand.Execute(null);
        main.ShowSettingsCommand.Execute(SettingsViewModel.AiTab);
        main.Settings!.SelectedTab = SettingsViewModel.GoogleServicesTab;

        Assert.Equal(AppPage.Settings, main.Page);
        Assert.Equal(SettingsViewModel.DatabaseTab, main.Settings.SelectedTab);
        Assert.False(main.Settings.CanOpenOtherTabs);
        Assert.Empty(main.Keywords.Rows);
    }

    [Fact]
    public async Task Connecting_from_settings_unlocks_the_app()
    {
        var main = Main(new ScriptedMigrator(ScriptedMigrator.NotConfigured, Result.Success()));
        await main.InitializeAsync();
        Assert.True(main.Settings!.IsDatabaseOnly);

        main.Settings.Database.SaveCommand.Execute(null);
        await main.Connection;

        Assert.False(main.IsLocked);
        Assert.True(main.Settings.CanOpenOtherTabs);
        Assert.True(main.ShowKeywordsCommand.CanExecute(null));
        main.ShowKeywordsCommand.Execute(null);
        Assert.Equal(AppPage.Keywords, main.Page);
    }

    [Fact]
    public async Task Returning_to_keywords_rereads_the_enabled_ai_models()
    {
        var main = Main(new ScriptedMigrator(Result.Success()));
        await main.InitializeAsync();
        Assert.False(main.Keywords.HasAiModels);

        _keywords.AiModels.Add(new("Claude", AiKind.Claude, "k", "claude-opus-5-5", "", true));
        main.ShowSettingsCommand.Execute(SettingsViewModel.AiTab);
        main.ShowKeywordsCommand.Execute(null);

        Assert.True(main.Keywords.HasAiModels);
    }

    [Fact]
    public async Task Keywords_page_opens_settings_on_the_requested_tab()
    {
        var main = Main(new ScriptedMigrator(Result.Success()));
        await main.InitializeAsync();
        main.ShowKeywordsCommand.Execute(null);

        var opener = main.Keywords.SettingsOpener;
        Assert.NotNull(opener);
        opener(SettingsViewModel.AiTab);

        Assert.Equal(AppPage.Settings, main.Page);
        Assert.Equal(SettingsViewModel.AiTab, main.Settings!.SelectedTab);
    }

    private static SettingsViewModel NewSettings() =>
        new(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(new FakeAiSettingsService(), new FakeDialogService()));

    [Fact]
    public void Every_enum_value_has_a_vietnamese_display_name()
    {
        Assert.All(Enum.GetValues<CampaignContentType>(), v => Assert.False(string.IsNullOrWhiteSpace(DisplayNames.Of(v))));
        Assert.All(Enum.GetValues<CampaignState>(), v => Assert.False(string.IsNullOrWhiteSpace(DisplayNames.Of(v))));
        Assert.Equal("Bài dài", DisplayNames.Of(CampaignContentType.LongForm));
        Assert.Equal("Đã hủy", DisplayNames.Of(CampaignState.Cancelled));
    }
}
