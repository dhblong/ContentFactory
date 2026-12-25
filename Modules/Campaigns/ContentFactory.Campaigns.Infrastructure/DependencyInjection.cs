using ContentFactory.Campaigns.Application;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Campaigns.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCampaignsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<ICampaignRepository, DapperCampaignRepository>();
        services.AddSingleton<ICampaignService, CampaignService>();
        services.AddSingleton<IArticlePlanner, ArticlePlanner>();
        services.AddSingleton<IArticlePlanningService, ArticlePlanningService>();
        return services;
    }
}
