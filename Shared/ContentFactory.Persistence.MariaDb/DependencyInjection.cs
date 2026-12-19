using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Persistence.MariaDb;

public static class DependencyInjection
{
    public static IServiceCollection AddMariaDbPersistence(this IServiceCollection services)
    {
        services.AddSingleton<IDbConnectionFactory, MySqlConnectionFactory>();
        services.AddSingleton<IDatabaseMigrator, DbUpDatabaseMigrator>();
        services.AddSingleton<IDatabaseConnectionTester, MySqlConnectionTester>();
        return services;
    }
}
