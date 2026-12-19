using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace ContentFactory.Persistence.MariaDb.Tests;

public sealed class ConnectionSettingsTests
{
    [Fact]
    public void Connection_string_is_built_from_the_database_section()
    {
        var configuration = Configure(("Database:Server", "db.local"), ("Database:Port", "3307"), ("Database:Database", "cf"), ("Database:UserName", "root"), ("Database:Password", "a;b\"c' d"));

        Assert.True(ConnectionStringReader.TryRead(configuration, out var connectionString));

        var parsed = new MySqlConnectionStringBuilder(connectionString);
        Assert.Equal("db.local", parsed.Server);
        Assert.Equal(3307u, parsed.Port);
        Assert.Equal("cf", parsed.Database);
        Assert.Equal("root", parsed.UserID);
        Assert.Equal("a;b\"c' d", parsed.Password);
    }

    [Fact]
    public void Missing_port_uses_the_default()
    {
        var configuration = Configure(("Database:Server", "h"), ("Database:Database", "d"), ("Database:UserName", "u"));

        Assert.True(ConnectionStringReader.TryRead(configuration, out var connectionString));
        Assert.Equal(3306u, new MySqlConnectionStringBuilder(connectionString).Port);
    }

    [Fact]
    public void Explicit_connection_string_overrides_the_database_section()
    {
        var configuration = Configure(("Database:Server", "file"), ("ConnectionStrings:ContentFactory", "Server=env;Database=x"));

        Assert.True(ConnectionStringReader.TryRead(configuration, out var connectionString));
        Assert.Equal("env", new MySqlConnectionStringBuilder(connectionString).Server);
    }

    [Fact]
    public void Nothing_configured_is_reported_as_not_configured()
    {
        Assert.False(ConnectionStringReader.TryRead(Configure(("Database:Server", " ")), out _));
    }

    [Fact]
    public async Task Tester_reports_unreachable_server_quickly()
    {
        var tester = new MySqlConnectionTester();
        var started = DateTime.UtcNow;

        var result = await tester.TestAsync(new DatabaseEndpoint("127.0.0.1", 1, "cf", "cf", "cf"), TestContext.Current.CancellationToken);

        Assert.True(result.IsFailure);
        Assert.Equal("Database.ConnectionFailed", result.Error.Code);
        Assert.False(string.IsNullOrWhiteSpace(result.Error.Message));
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Tester_connects_to_a_real_server()
    {
        var connectionString = Environment.GetEnvironmentVariable("CF_TEST_MARIADB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(connectionString), "CF_TEST_MARIADB is not set.");
        var parsed = new MySqlConnectionStringBuilder(connectionString);

        var result = await new MySqlConnectionTester().TestAsync(
            new DatabaseEndpoint(parsed.Server, (int)parsed.Port, parsed.Database, parsed.UserID, parsed.Password),
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : null);
    }

    private static IConfiguration Configure(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();
}
