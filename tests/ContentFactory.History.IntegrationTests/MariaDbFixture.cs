using ContentFactory.Crawler.Infrastructure;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using ContentFactory.SeoAudit.Infrastructure;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

[assembly: AssemblyFixture(typeof(ContentFactory.History.IntegrationTests.MariaDbFixture))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace ContentFactory.History.IntegrationTests;

/// <summary>Uses the database in CF_TEST_MARIADB. Tests wipe the crawl_ and seo_ tables, so never point it at real data.</summary>
public sealed class MariaDbFixture : IDisposable
{
    public const string VariableName = "CF_TEST_MARIADB";

    public MariaDbFixture()
    {
        var connectionString = Environment.GetEnvironmentVariable(VariableName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = connectionString,
            })
            .Build();

        Services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddMariaDbPersistence()
            .AddCrawlerModule()
            .AddSeoAuditModule()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var migrated = Services.GetRequiredService<IDatabaseMigrator>().Migrate();
        MigrationError = migrated.IsFailure ? migrated.Error.Message : null;
    }

    public ServiceProvider? Services { get; }

    public string? MigrationError { get; }

    /// <summary>Skips the test without a database; otherwise empties the history tables and returns the services.</summary>
    public async Task<IServiceProvider> RequireEmptyAsync()
    {
        Assert.SkipWhen(Services is null, $"Set {VariableName} to a test database connection string to run MariaDB tests.");
        Assert.True(MigrationError is null, $"Migration failed: {MigrationError}");
        await using var connection = await Services!.GetRequiredService<IDbConnectionFactory>().OpenConnectionAsync(TestContext.Current.CancellationToken);
        foreach (var table in new[] { "crawl_sites", "seo_audits", "seo_source_summaries", "seo_focus_keywords" })
        {
            await connection.ExecuteAsync($"DELETE FROM {table}");
        }

        return Services;
    }

    public void Dispose() => Services?.Dispose();
}
