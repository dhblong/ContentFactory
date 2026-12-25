using ContentFactory.Ai;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Infrastructure;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Keywords.IntegrationTests;

/// <summary>Uses the database in CF_TEST_MARIADB. Tests wipe the keyword tables, so never point it at real data.</summary>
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
            .AddKeywordsModule()
            .AddSingleton<IKeywordMetricsSource, UnusedPorts>()
            .AddSingleton<ISearchQuerySource, UnusedPorts>()
            .AddSingleton<ILsiGenerator, UnusedPorts>()
            .AddSingleton<IEnabledAiModels, UnusedPorts>()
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

/// <summary>Cổng ngoài do Shell cung cấp; test lưu trữ không gọi tới.</summary>
internal sealed class UnusedPorts : IKeywordMetricsSource, ISearchQuerySource, ILsiGenerator, IEnabledAiModels
{
    public Task<KeywordMetricsLookup> GetMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct) => throw new NotSupportedException();

    public Task<KeywordIdeaPage> GetIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<SearchQueryRow>> GetQueriesAsync(string site, SearchPeriod period, CancellationToken ct) => throw new NotSupportedException();

    public Task<IReadOnlyList<string>> GenerateAsync(string keyword, AiModelChoice model, CancellationToken ct) => throw new NotSupportedException();

    public IReadOnlyList<AiModelChoice> ListEnabled() => [];
}
