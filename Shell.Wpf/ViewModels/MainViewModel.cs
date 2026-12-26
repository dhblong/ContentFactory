using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.Startup;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DatabaseStartup startup;
    private readonly Func<SettingsViewModel> settingsFactory;
    private int _attempt;

    public MainViewModel(
        CampaignListViewModel campaigns,
        CrawlerViewModel crawler,
        KeywordsViewModel keywords,
        WritingStylesViewModel writingStyles,
        BusinessFactsViewModel businessFacts,
        PromptTemplatesViewModel promptTemplates,
        DatabaseStartup startup,
        Func<SettingsViewModel> settingsFactory)
    {
        Campaigns = campaigns;
        Crawler = crawler;
        Keywords = keywords;
        WritingStyles = writingStyles;
        BusinessFacts = businessFacts;
        PromptTemplates = promptTemplates;
        this.startup = startup;
        this.settingsFactory = settingsFactory;
        Crawler.CampaignOpener = OpenCampaignAsync;
        Keywords.SettingsOpener = ShowSettings;
        Keywords.CampaignCreator = CreateCampaignAsync;
        Campaigns.Editor.Plan.SettingsOpener = ShowSettings;
        Campaigns.Editor.Written.SettingsOpener = ShowSettings;
        WritingStyles.SettingsOpener = ShowSettings;
        BusinessFacts.SettingsOpener = ShowSettings;
        PromptTemplates.TemplatesChanged += (_, _) => Campaigns.Editor.NotifyTemplatesChanged();
        BusinessFacts.ProfilesChanged += (_, _) =>
            Campaigns.Editor.SetBusinessProfiles([.. BusinessFacts.Profiles.Select(p => new BusinessProfileOption(p.Id, p.Name))]);
        WritingStyles.StylesChanged += (_, _) =>
            Campaigns.Editor.SetWritingStyles([.. WritingStyles.Styles.Select(s => new WritingStyleOption(s.Id, s.Name))]);
    }

    public string Title => "ContentFactory";

    public CampaignListViewModel Campaigns { get; }

    /// <summary>Lives as long as the window: leaving the page neither stops the crawl nor drops its results.</summary>
    public CrawlerViewModel Crawler { get; }

    public KeywordsViewModel Keywords { get; }

    public WritingStylesViewModel WritingStyles { get; }

    public BusinessFactsViewModel BusinessFacts { get; }

    public PromptTemplatesViewModel PromptTemplates { get; }

    public IReadOnlyList<NavItem> ComingSoon { get; } =
    [
        new("Xuất bản", "\uF1D8"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle), nameof(PageSubtitle))]
    public partial AppPage Page { get; private set; }

    /// <summary>Tiêu đề lớn ở đầu vùng nội dung, cũng là mục cuối của breadcrumb.</summary>
    public string PageTitle => Page switch
    {
        AppPage.Keywords => "Từ khóa",
        AppPage.WritingStyles => "Bài viết mẫu",
        AppPage.BusinessFacts => "Hồ sơ thông tin",
        AppPage.PromptTemplates => "Mẫu prompt",
        AppPage.Crawler => "Crawler",
        AppPage.Settings => "Cài đặt",
        _ => "Chiến dịch",
    };

    public string PageSubtitle => Page switch
    {
        AppPage.Keywords => "Kho từ khóa chung · lượng tìm kiếm toàn Việt Nam, tiếng Việt",
        AppPage.BusinessFacts => "Sản phẩm, giá, chính sách và kinh nghiệm thật để AI dùng khi viết bài",
        AppPage.PromptTemplates => "Câu chữ và hướng biến thể app dùng để ghép prompt viết bài",
        AppPage.WritingStyles => "Bài mẫu để AI rút ra văn phong, dùng khi viết và chấm bài",
        AppPage.Crawler => "Quét website và chấm điểm SEO",
        AppPage.Settings => "Cơ sở dữ liệu và AI lưu trong config.xml · OAuth Google mã hóa theo tài khoản Windows",
        _ => "Lên kế hoạch và quản lý chiến dịch nội dung",
    };

    /// <summary>Sidebar thu gọn chỉ còn icon (bấm nút ☰ trên header).</summary>
    [ObservableProperty]
    public partial bool IsSidebarCollapsed { get; set; }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    /// <summary>The open settings page; null while another page is shown.</summary>
    [ObservableProperty]
    public partial SettingsViewModel? Settings { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocked))]
    [NotifyCanExecuteChangedFor(nameof(ShowCampaignsCommand), nameof(ShowKeywordsCommand), nameof(ShowWritingStylesCommand), nameof(ShowBusinessFactsCommand), nameof(ShowPromptTemplatesCommand), nameof(ShowCrawlerCommand))]
    public partial bool IsDatabaseReady { get; private set; }

    /// <summary>Chưa có cơ sở dữ liệu: chỉ được mở Cài đặt → Cơ sở dữ liệu.</summary>
    public bool IsLocked => !IsDatabaseReady;

    [ObservableProperty]
    public partial bool IsConnecting { get; private set; }

    partial void OnIsDatabaseReadyChanged(bool value)
    {
        Crawler.CanUseDatabase = value;
        if (Settings is not null)
        {
            Settings.IsDatabaseOnly = !value;
        }
    }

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
            // Trước chiến dịch: form chiến dịch cần danh sách văn phong và hồ sơ để hiện tên.
            await WritingStyles.LoadCommand.ExecuteAsync(null);
            await BusinessFacts.LoadCommand.ExecuteAsync(null);
            await Campaigns.LoadCommand.ExecuteAsync(null);
            await Keywords.LoadCommand.ExecuteAsync(null);
        }
        else
        {
            // App bị khóa: đưa thẳng tới chỗ duy nhất còn dùng được.
            ShowSettings(SettingsViewModel.DatabaseTab);
        }
    }

    private bool CanNavigate() => IsDatabaseReady;

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => InitializeAsync();

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowCampaigns()
    {
        if (IsLocked)
        {
            return;
        }

        CloseSettings();
        Campaigns.Editor.Plan.RefreshAiModels();
        Campaigns.Editor.Written.RefreshAiModels();
        Campaigns.Editor.RefreshOpenTab();
        Page = AppPage.Campaigns;
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowKeywords()
    {
        if (IsLocked)
        {
            return;
        }

        CloseSettings();
        Keywords.RefreshAiModels();
        Page = AppPage.Keywords;
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowWritingStyles()
    {
        if (IsLocked)
        {
            return;
        }

        CloseSettings();
        WritingStyles.RefreshAiModels();
        Page = AppPage.WritingStyles;
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowBusinessFacts()
    {
        if (IsLocked)
        {
            return;
        }

        CloseSettings();
        BusinessFacts.RefreshAiModels();
        Page = AppPage.BusinessFacts;
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private Task ShowPromptTemplatesAsync()
    {
        if (IsLocked)
        {
            return Task.CompletedTask;
        }

        CloseSettings();
        Page = AppPage.PromptTemplates;
        return PromptTemplates.OpenAsync();
    }

    [RelayCommand(CanExecute = nameof(CanNavigate))]
    private void ShowCrawler()
    {
        if (IsLocked)
        {
            return;
        }

        CloseSettings();
        Page = AppPage.Crawler;
    }

    private async Task CreateCampaignAsync(string groupName)
    {
        if (!IsLocked && await Campaigns.CreateFromGroupAsync(groupName))
        {
            ShowCampaigns();
        }
    }

    private async Task OpenCampaignAsync(Guid id)
    {
        if (IsLocked)
        {
            return;
        }

        ShowCampaigns();
        await Campaigns.OpenAsync(id);
    }

    /// <summary>Opens the settings page on the given tab (0 = database, 1 = AI, 2 = Google), reloading config.xml.</summary>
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
        settings.IsDatabaseOnly = IsLocked;
        settings.SelectedTab = tab;
        settings.Database.Saved += OnDatabaseSaved;
        Settings = settings;
        Page = AppPage.Settings;
    }

    // New database values: drop the open campaign (it may belong to the old database) and reconnect.
    private void OnDatabaseSaved(object? sender, EventArgs e)
    {
        Campaigns.Editor.Written.StopCommand.Execute(null);
        Campaigns.CloseCampaign();
        Connection = InitializeAsync();
    }

    /// <summary>Gọi trước khi đóng cửa sổ.</summary>
    /// <returns>False khi người dùng muốn để app viết tiếp.</returns>
    public async Task<bool> PrepareToCloseAsync(IDialogService dialogs)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var written = Campaigns.Editor.Written;
        if (written.HasUnsavedEdit && !dialogs.Confirm("Bài viết đang sửa chưa được lưu. Bỏ phần đang sửa và đóng app?"))
        {
            return false;
        }

        if (PromptTemplates.IsDirty && !dialogs.Confirm("Mẫu prompt đang sửa chưa được lưu. Bỏ phần đang sửa và đóng app?"))
        {
            return false;
        }

        if (written.IsRunning)
        {
            if (!dialogs.Confirm("AI đang viết hoặc chấm bài. Dừng lại và đóng app? Bài đang làm dở sẽ phải làm lại từ đầu."))
            {
                return false;
            }

            await written.StopAndWaitAsync();
        }

        return true;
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
