using ContentFactory.Persistence.Abstractions;
using ContentFactory.Persistence.MariaDb;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Persistence.MariaDb.Tests;

public sealed class MariaDbPersistenceTests : IDisposable
{
    private readonly List<ServiceProvider> _providers = [];

    private const string UnreachableServer = "Server=127.0.0.1;Port=1;Database=cf;User ID=cf;Password=cf;Connection Timeout=2";

    [Fact]
    public async Task Missing_connection_string_throws_clear_message()
    {
        var factory = Resolve<IDbConnectionFactory>(connectionString: null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => factory.OpenConnectionAsync(TestContext.Current.CancellationToken));

        Assert.Contains("ConnectionStrings:ContentFactory", ex.Message);
    }

    [Fact]
    public async Task Whitespace_connection_string_throws_clear_message()
    {
        var factory = Resolve<IDbConnectionFactory>(connectionString: "   ");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => factory.OpenConnectionAsync(TestContext.Current.CancellationToken));

        Assert.Contains("ConnectionStrings:ContentFactory", ex.Message);
    }

    [Fact]
    public async Task Cancelled_token_stops_before_connecting()
    {
        var factory = Resolve<IDbConnectionFactory>(UnreachableServer);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => factory.OpenConnectionAsync(new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Registers_abstractions_in_container()
    {
        using var provider = BuildProvider(connectionString: null);

        Assert.NotNull(provider.GetRequiredService<IDbConnectionFactory>());
        Assert.NotNull(provider.GetRequiredService<IDatabaseConnectionTester>());
        Assert.NotNull(provider.GetRequiredService<IDatabaseMigrator>());
    }

    [Fact]
    public void Every_module_can_register_its_own_migration_scripts()
    {
        var first = new MigrationScriptSource(typeof(MariaDbPersistenceTests).Assembly);
        var second = new MigrationScriptSource(typeof(IDbConnectionFactory).Assembly);

        using var provider = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton(first)
            .AddMariaDbPersistence()
            .AddSingleton(second)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.Equal([first, second], provider.GetServices<MigrationScriptSource>());
        Assert.NotNull(provider.GetRequiredService<IDatabaseMigrator>());
    }

    [Fact]
    public void Migrate_without_connection_string_returns_failure()
    {
        var result = Resolve<IDatabaseMigrator>(connectionString: null).Migrate();

        Assert.True(result.IsFailure);
        Assert.Equal(PersistenceErrors.NotConfiguredCode, result.Error.Code);
    }

    [Fact]
    public void Migrate_against_unreachable_server_returns_failure_instead_of_throwing()
    {
        var result = Resolve<IDatabaseMigrator>(UnreachableServer).Migrate();

        Assert.True(result.IsFailure);
        Assert.Equal("Database.MigrationFailed", result.Error.Code);
    }

    private T Resolve<T>(string? connectionString)
        where T : notnull
    {
        var provider = BuildProvider(connectionString);
        _providers.Add(provider);
        return provider.GetRequiredService<T>();
    }

    public void Dispose() => _providers.ForEach(p => p.Dispose());

    private static ServiceProvider BuildProvider(string? connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}"] = connectionString,
            })
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddMariaDbPersistence()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
