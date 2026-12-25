using ContentFactory.Persistence.Abstractions;
using ContentFactory.WritingStyles.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.WritingStyles.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddWritingStylesModule(this IServiceCollection services)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<IWritingStyleRepository, DapperWritingStyleRepository>();
        services.AddSingleton<IStyleAnalyzer, StyleAnalyzer>();
        services.AddSingleton<IArticleReader, ArticleReader>();
        services.AddSingleton<IWritingStyleService, WritingStyleService>();
        return services;
    }
}
