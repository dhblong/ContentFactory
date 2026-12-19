using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddContentGenerationModule(this IServiceCollection services, IConfiguration configuration) => services;
}
