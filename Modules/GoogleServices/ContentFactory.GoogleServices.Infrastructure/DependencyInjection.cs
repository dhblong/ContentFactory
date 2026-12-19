using ContentFactory.GoogleServices.Application;
using Google.Apis.Util.Store;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.GoogleServices.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddGoogleServicesModule(this IServiceCollection services)
    {
        services.AddSingleton<IDataStore, DpapiTokenDataStore>();
        services.AddHttpClient(GoogleAuthorizationService.HttpClientName);
        services.AddSingleton<IGoogleAuthorizationService, GoogleAuthorizationService>();
        return services;
    }
}
