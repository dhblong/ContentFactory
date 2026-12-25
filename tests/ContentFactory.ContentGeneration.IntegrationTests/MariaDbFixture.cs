using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Infrastructure;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.IntegrationTests;

/// <summary>Uses the database in CF_TEST_MARIADB. Tests wipe the article tables, so never point it at real data.</summary>
public sealed class MariaDbFixture : IDisposable
{
    public const string VariableName = "CF_TEST_MARIADB";

    public MariaDbFixture()
    {
        ConnectionString = Environment.GetEnvironmentVariable(VariableName);
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            return;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = ConnectionString,
            })
            .Build();

        Services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddSingleton(TimeProvider.System)
            .AddMariaDbPersistence()
            .AddContentGenerationModule(configuration)
            .AddSingleton<IEnabledAiModels, NoAiModels>()
            .AddAi()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        var migrated = Services.GetRequiredService<IDatabaseMigrator>().Migrate();
        MigrationError = migrated.IsFailure ? migrated.Error.Message : null;
    }

    public string? ConnectionString { get; }

    public ServiceProvider? Services { get; }

    public string? MigrationError { get; }

    public IServiceProvider Require()
    {
        Assert.SkipWhen(Services is null, $"Set {VariableName} to a test database connection string to run MariaDB tests.");
        Assert.True(MigrationError is null, $"Migration failed: {MigrationError}");
        return Services!;
    }

    public void Dispose() => Services?.Dispose();
}

/// <summary>Các test cơ sở dữ liệu không gọi AI; Shell mới cung cấp danh sách AI thật.</summary>
internal sealed class NoAiModels : IEnabledAiModels
{
    public IReadOnlyList<AiModelChoice> ListEnabled() => [];
}
