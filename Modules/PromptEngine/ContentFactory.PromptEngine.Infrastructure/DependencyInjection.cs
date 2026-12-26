using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.PromptEngine.Application;

namespace ContentFactory.PromptEngine.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPromptEngineModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<IContentHasher, Sha256ContentHasher>();
        services.AddSingleton<IPromptLibrary, DapperPromptLibrary>();
        services.AddSingleton<ICombinationStrategy, BalancedRoundRobinStrategy>();
        services.AddSingleton<IPromptCompiler, PromptCompiler>();
        services.AddSingleton<PromptEngineService>();
        services.AddSingleton<IPromptTemplateService, PromptTemplateService>();
        services.AddSingleton<IArticlePromptBuilder, ArticlePromptBuilder>();
        return services;
    }
}
