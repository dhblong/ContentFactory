using ContentFactory.ContentGeneration.Application;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddContentGenerationModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<IWrittenArticleRepository, DapperWrittenArticleRepository>();
        services.AddSingleton<IArticleWritingService, ArticleWritingService>();
        services.AddSingleton<IArticleReviewService, ArticleReviewService>();
        return services;
    }
}
