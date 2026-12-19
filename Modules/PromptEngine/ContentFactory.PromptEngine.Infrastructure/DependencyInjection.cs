using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.PromptEngine.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPromptEngineModule(this IServiceCollection services, IConfiguration configuration) => services;
}
