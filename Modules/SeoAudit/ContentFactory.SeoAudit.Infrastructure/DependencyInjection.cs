using ContentFactory.Persistence.Abstractions;
using ContentFactory.SeoAudit.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.SeoAudit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddSeoAuditModule(this IServiceCollection services)
    {
        services.AddSingleton<IHtmlFactsReader, AngleSharpFactsReader>();
        services.AddSingleton<ISeoAuditor, SeoAuditor>();
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<ISeoHistory, DapperSeoHistory>();
        return services;
    }
}
