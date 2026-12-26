using ContentFactory.Ai;
using ContentFactory.BusinessFacts.Infrastructure;
using ContentFactory.Campaigns.Infrastructure;
using ContentFactory.ContentGeneration.Infrastructure;
using ContentFactory.Crawler.Infrastructure;
using ContentFactory.GoogleServices.Infrastructure;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Infrastructure;
using ContentFactory.Markup;
using ContentFactory.Persistence.MariaDb;
using ContentFactory.PromptEngine.Infrastructure;
using ContentFactory.PublishingExport.Infrastructure;
using ContentFactory.SeoAudit.Infrastructure;
using ContentFactory.Settings.Infrastructure;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.Services.Keywords;
using ContentFactory.Shell.Wpf.Startup;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Infrastructure;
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
        services.AddAi();

        services
            .AddSettingsModule(settingsFile)
            .AddCampaignsModule(configuration)
            .AddPromptEngineModule(configuration)
            .AddContentGenerationModule(configuration)
            .AddPublishingExportModule(configuration)
            .AddCrawlerModule()
            .AddSeoAuditModule()
            .AddGoogleServicesModule()
            .AddKeywordsModule()
            .AddWritingStylesModule()
            .AddBusinessFactsModule();
        services.AddMarkup();

        // Modules never reference each other: the keyword bank reaches Google and the AI settings through these adapters.
        services.AddSingleton<IKeywordMetricsSource, GoogleKeywordMetricsSource>();
        services.AddSingleton<ISearchQuerySource, GoogleSearchQuerySource>();
        services.AddSingleton<IArticlePageSource, CrawlerArticlePageSource>();
        services.AddSingleton<IEnabledAiModels, AiSettingsModelCatalog>();

        services.AddSingleton<DatabaseStartup>();
        services.AddSingleton<WpfToastService>();
        services.AddSingleton<AiActivityIndicator>();
        services.AddSingleton<IDialogService, WpfDialogService>();
        services.AddSingleton<IKeepAwake, WindowsKeepAwake>();
        services.AddSingleton<ArticlePromptComposer>();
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
        services.AddSingleton<KeywordsViewModel>();
        services.AddSingleton<WritingStylesViewModel>();
        services.AddSingleton<BusinessFactsViewModel>();
        services.AddSingleton<PromptTemplatesViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();

        return services;
    }
}
