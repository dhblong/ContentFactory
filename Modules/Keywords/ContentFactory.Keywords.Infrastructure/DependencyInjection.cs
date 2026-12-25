using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Infrastructure.Lsi;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Keywords.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddKeywordsModule(this IServiceCollection services)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<IKeywordRepository, DapperKeywordRepository>();
        services.AddSingleton<IKeywordService, KeywordService>();
        services.AddSingleton<ILsiGenerator, LsiGenerator>();
        services.AddSingleton<IKeywordJudge, KeywordJudge>();
        services.AddSingleton<IKeywordGrouper, KeywordGrouper>();
        return services;
    }
}
