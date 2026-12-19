using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.PublishingExport.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPublishingExportModule(this IServiceCollection services, IConfiguration configuration) => services;
}
