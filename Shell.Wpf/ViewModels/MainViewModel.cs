using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Shell.Wpf.Startup;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DatabaseStartup startup;
    private readonly Func<SettingsViewModel> settingsFactory;
    private int _attempt;

    public MainViewModel(CampaignListViewModel campaigns, CrawlerViewModel crawler, DatabaseStartup startup, Func<SettingsViewModel> settingsFactory)
    {
        Campaigns = campaigns;
        Crawler = crawler;
        this.startup = startup;
        this.settingsFactory = settingsFactory;
        Crawler.CampaignOpener = OpenCampaignAsync;
    }

    public string Title => "ContentFactory";

    public CampaignListViewModel Campaigns { get; }

    /// <summary>Lives as long as the window: leaving the page neither stops the crawl nor drops its results.</summary>
    public CrawlerViewModel Crawler { get; }

    public IReadOnlyList<NavItem> ComingSoon { get; } =
    [
        new("Prompt", "\uE8BD"),
        new("Sinh nội dung", "\uE945"),
        new("Xuất bản", "\uE898"),
    ];

    [ObservableProperty]
    public partial AppPage Page { get; private set; }

    /// <summary>The open settings page; null while another page is shown.</summary>
    [ObservableProperty]
    public partial SettingsViewModel? Settings { get; private set; }

    [ObservableProperty]
    public partial bool IsDatabaseReady { get; private set; }

    [ObservableProperty]
    public partial bool IsConnecting { get; private set; }

    partial void OnIsDatabaseReadyChanged(bool value) => Crawler.CanUseDatabase = value;

    [ObservableProperty]
    public partial string DatabaseMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RetryCommand))]
    public partial bool CanRetry { get; private set; }

    /// <summary>The latest connection attempt started from the settings page.</summary>
    public Task Connection { get; private set; } = Task.CompletedTask;

    public async Task InitializeAsync()
    {
        // Only the latest attempt may update the screen: an older one can finish later (e.g. a timed-out old host).
        var attempt = ++_attempt;
        IsDatabaseReady = false;
        IsConnecting = true;
        CanRetry = false;
        DatabaseMessage = "Đang kết nối cơ sở dữ liệu…";
        // A firewalled host can take the full connect timeout (~15 s); keep the window responsive meanwhile.
        var status = await Task.Run(startup.Initialize);
        if (attempt != _attempt)
        {
            return;
        }

        IsConnecting = false;
        IsDatabaseReady = status.State == DatabaseState.Ready;
        DatabaseMessage = status.Message;
        CanRetry = status.State == DatabaseState.Failed;
        if (IsDatabaseReady)
        {
            await Campaigns.LoadCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => InitializeAsync();

    [RelayCommand]
    private void ShowCampaigns()
    {
        CloseSettings();
        Page = AppPage.Campaigns;
    }

    [RelayCommand]
    private void ShowCrawler()
    {
        CloseSettings();
        Page = AppPage.Crawler;
    }

    private async Task OpenCampaignAsync(Guid id)
    {
        ShowCampaigns();
        await Campaigns.OpenAsync(id);
    }

    /// <summary>Opens the settings page on the given tab (0 = database, 1 = AI), reloading config.xml.</summary>
    [RelayCommand]
    private void ShowSettings(int tab)
    {
        // Already open: only switch tab, so values typed but not saved are kept.
        if (Settings is not null)
        {
            Settings.SelectedTab = tab;
            return;
        }

        var settings = settingsFactory();
        settings.SelectedTab = tab;
        settings.Database.Saved += OnDatabaseSaved;
        Settings = settings;
        Page = AppPage.Settings;
    }

    // New database values: drop the open campaign (it may belong to the old database) and reconnect.
    private void OnDatabaseSaved(object? sender, EventArgs e)
    {
        Campaigns.CloseCampaign();
        Connection = InitializeAsync();
    }

    private void CloseSettings()
    {
        if (Settings is not null)
        {
            Settings.Database.Saved -= OnDatabaseSaved;
            Settings = null;
        }
    }
}
