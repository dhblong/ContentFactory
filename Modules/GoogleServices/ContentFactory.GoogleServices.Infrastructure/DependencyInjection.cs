using ContentFactory.GoogleServices.Application;
using Google.Apis.Util.Store;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.Versioning;

namespace ContentFactory.GoogleServices.Infrastructure;

public static class DependencyInjection
{
    [SupportedOSPlatform("windows")]
    public static IServiceCollection AddGoogleServicesModule(this IServiceCollection services)
    {
        services.AddSingleton<IDataStore, DpapiTokenDataStore>();
        services.AddHttpClient(GoogleAuthorizationService.HttpClientName);
        services.AddSingleton<IGoogleAuthorizationService, GoogleAuthorizationService>();
        services.AddSingleton(sp => new GoogleAdsThrottle(sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IGoogleAdsAccountSettings, GoogleAdsAccountSettings>();
        services.AddSingleton<IGoogleKeywordPlanner, GoogleKeywordPlanner>();
        services.AddSingleton<IGoogleSearchConsole, GoogleSearchConsole>();
        return services;
    }
}
