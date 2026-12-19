using ContentFactory.Campaigns.Infrastructure;
using ContentFactory.ContentGeneration.Infrastructure;
using ContentFactory.Crawler.Infrastructure;
using ContentFactory.GoogleServices.Infrastructure;
using ContentFactory.Persistence.MariaDb;
using ContentFactory.PromptEngine.Infrastructure;
using ContentFactory.PublishingExport.Infrastructure;
using ContentFactory.SeoAudit.Infrastructure;
using ContentFactory.Settings.Infrastructure;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContentFactory.Shell.Wpf;

public static class CompositionRoot
{
    public static IServiceCollection AddContentFactory(this IServiceCollection services, IConfiguration configuration, XmlSettingsFile settingsFile)
    {
        services.TryAddSingleton(configuration);
        services.TryAddSingleton(TimeProvider.System);

        // The only line that picks the database provider.
        services.AddMariaDbPersistence();

        services
            .AddSettingsModule(settingsFile)
            .AddCampaignsModule(configuration)
            .AddPromptEngineModule(configuration)
            .AddContentGenerationModule(configuration)
            .AddPublishingExportModule(configuration)
            .AddCrawlerModule()
            .AddSeoAuditModule()
            .AddGoogleServicesModule();

        services.AddSingleton<DatabaseStartup>();
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<CampaignEditorViewModel>();
        services.AddSingleton<CampaignListViewModel>();
        services.AddTransient<DatabaseSettingsViewModel>();
        services.AddTransient<AiSettingsViewModel>();
        services.AddTransient<GoogleServicesSettingsViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddSingleton<Func<SettingsViewModel>>(sp => sp.GetRequiredService<SettingsViewModel>);
        // One instance for the whole session: a crawl keeps running and keeps its results while other pages are shown.
        services.AddSingleton<CrawlArchive>();
        services.AddSingleton<CrawlerViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();

        return services;
    }
}
