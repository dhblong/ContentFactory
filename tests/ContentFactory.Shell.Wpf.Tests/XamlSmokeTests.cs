using System.Windows;
using System.Windows.Controls;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.Shell.Wpf.Views;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Loads every view with the app's resources, so a missing StaticResource fails here and not at run time.</summary>
public sealed class XamlSmokeTests
{
    [Fact]
    public void Campaign_views_load_with_app_resources() => WpfUiThread.Run(() =>
    {
        var (list, editor) = Campaigns();
        editor.StartNew();

        Render(new CampaignListView { DataContext = list });
        Render(new CampaignEditorView { DataContext = editor });
    });

    [Fact]
    public void State_filter_starts_on_all_states() => WpfUiThread.Run(() =>
    {
        var view = new CampaignListView { DataContext = Campaigns().List };
        Render(view);

        Assert.Equal(0, ((ComboBox)view.FindName("StateFilterBox")).SelectedIndex);
    });

    [Fact]
    public void Settings_views_load_with_app_resources() => WpfUiThread.Run(() =>
    {
        var ai = new FakeAiSettingsService();
        ai.Stored.Add(new("Gemini", ContentFactory.Settings.Application.Contracts.AiProviderKind.Gemini, "k", "m", string.Empty, true, true));
        var settings = new SettingsViewModel(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(ai));

        Render(new SettingsView { DataContext = settings });
        settings.SelectedTab = SettingsViewModel.AiTab;
        Render(new AiSettingsView { DataContext = settings.Ai });
        Render(new DatabaseSettingsView { DataContext = settings.Database });
    });

    [Fact]
    public void Main_window_loads_on_both_pages() => WpfUiThread.Run(() =>
    {
        var (list, _) = Campaigns();
        var main = new MainViewModel(
            list,
            CrawlerVm.Create(new FakeCrawler(), new FakeCampaignService(), new FakeDialogService()),
            new DatabaseStartup(new ScriptedMigrator(Result.Success()), new FakeSettingsService()),
            () => new SettingsViewModel(new DatabaseSettingsViewModel(new FakeSettingsService()), new AiSettingsViewModel(new FakeAiSettingsService())));
        var window = new MainWindow(main);

        Render((FrameworkElement)window.Content);
        main.ShowSettingsCommand.Execute(SettingsViewModel.AiTab);
        Render((FrameworkElement)window.Content);
        main.ShowCrawlerCommand.Execute(null);
        Render((FrameworkElement)window.Content);
        window.Close();
    });

    [Fact]
    public void Crawler_view_loads_with_app_resources() => WpfUiThread.Run(() =>
    {
        var crawler = new FakeCrawler();
        crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a", status: 404), FakeCrawler.Page("/b", h1: false)]);
        var vm = CrawlerVm.Create(crawler, new FakeCampaignService(), new FakeDialogService());
        vm.StartUrl = "a.com";
        vm.StartCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        var view = new CrawlerView { DataContext = vm };

        Render(view);
        var grid = (System.Windows.Controls.DataGrid)view.FindName("ResultsGrid");
        Assert.Equal(3, grid.Items.Count);

        vm.SelectedRow = vm.VisibleRows[0];
        vm.SelectedFilter = vm.Filters[1];
        Render(view);
        Assert.Single(grid.Items);
    });

    [Fact]
    public void Crawler_view_shows_scores_comparison_and_history() => WpfUiThread.Run(() =>
    {
        var crawls = new FakeCrawlHistory();
        var seo = new FakeSeoHistory();
        var previous = crawls.Seed(DateTimeOffset.UtcNow.AddDays(-1), ContentFactory.Crawler.Application.CrawlRunStatus.Completed,
            [FakeCrawler.Page("/"), FakeCrawler.Page("/old")]);
        seo.Seed(previous.Id, ("/", 40), ("/old", 90));
        var crawler = new FakeCrawler();
        crawler.Pages.AddRange([FakeCrawler.Page("/", links: ["/a"]), FakeCrawler.Page("/a")]);
        var vm = CrawlerVm.Create(crawler, new FakeCampaignService(), new FakeDialogService(), crawls, seo);
        vm.StartUrl = "a.com";
        vm.CanUseDatabase = true;
        vm.StartCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        vm.ShowHistory = true;
        vm.SelectedRow = vm.VisibleRows[0];
        var view = new CrawlerView { DataContext = vm };

        Render(view);

        Assert.True(vm.IsComparing);
        Assert.Equal(2, vm.HistoryItems.Count);
        vm.SelectedFilter = vm.Filters.Single(f => f.Title == "Trang biến mất");
        Render(view);
        Assert.Single(((System.Windows.Controls.DataGrid)view.FindName("ResultsGrid")).Items);
    });

    [Fact]
    public void Empty_crawler_view_loads() => WpfUiThread.Run(() =>
    {
        Render(new CrawlerView { DataContext = CrawlerVm.Create(new FakeCrawler(), new FakeCampaignService(), new FakeDialogService()) });
    });

    private static (CampaignListViewModel List, CampaignEditorViewModel Editor) Campaigns()
    {
        var service = new FakeCampaignService();
        var dialogs = new FakeDialogService();
        var editor = new CampaignEditorViewModel(service, dialogs);
        return (new CampaignListViewModel(service, editor, dialogs), editor);
    }

    private static void Render(FrameworkElement element)
    {
        element.Measure(new Size(1300, 800));
        element.Arrange(new Rect(0, 0, 1300, 800));
        element.UpdateLayout();
    }
}
