using ContentFactory.Settings.Application;
using ContentFactory.Settings.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Settings.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registers the settings module over the same config.xml instance the configuration reads.</summary>
    public static IServiceCollection AddSettingsModule(this IServiceCollection services, XmlSettingsFile file)
    {
        services.AddSingleton(file);
        services.AddSingleton<ISettingsStore, XmlSettingsStore>();
        services.AddSingleton<IDatabaseConnectionChecker, DatabaseConnectionChecker>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IAiSettingsStore, XmlAiSettingsStore>();
        services.AddSingleton<IAiSettingsService, AiSettingsService>();
        services.AddHttpClient(AiModelCatalog.HttpClientName, client => client.Timeout = AiModelCatalog.Timeout);
        services.AddSingleton<IAiModelCatalog, AiModelCatalog>();
        return services;
    }
}
