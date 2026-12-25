using ContentFactory.BusinessFacts.Application;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.BusinessFacts.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBusinessFactsModule(this IServiceCollection services)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<IBusinessFactRepository, DapperBusinessFactRepository>();
        services.AddSingleton<IFactExtractor, FactExtractor>();
        services.AddSingleton<IBusinessFactService, BusinessFactService>();
        return services;
    }
}
