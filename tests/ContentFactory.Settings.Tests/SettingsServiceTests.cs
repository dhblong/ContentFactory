using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Settings.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private static readonly DatabaseSettingsDto Valid = new(" db.local ", 3307, " cf ", " root ", "p;a\"ss");

    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;
    private readonly RecordingConnectionTester _tester = new();
    private readonly XmlSettingsFile _file;
    private readonly ServiceProvider _provider;
    private readonly ISettingsService _service;

    public SettingsServiceTests()
    {
        _file = new XmlSettingsFile(Path.Combine(_dir, "config.xml"));
        _file.Load();
        _provider = new ServiceCollection()
            .AddSingleton<IDatabaseConnectionTester>(_tester)
            .AddSettingsModule(_file)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _service = _provider.GetRequiredService<ISettingsService>();
    }

    public void Dispose()
    {
        _provider.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Unset_database_settings_use_defaults()
    {
        Assert.Equal(new DatabaseSettingsDto(string.Empty, 3306, string.Empty, string.Empty, string.Empty), _service.GetDatabase());
    }

    [Fact]
    public void Saved_settings_are_read_back_trimmed_with_password_verbatim()
    {
        Assert.True(_service.SaveDatabase(Valid).IsSuccess);

        Assert.Equal(new DatabaseSettingsDto("db.local", 3307, "cf", "root", "p;a\"ss"), _service.GetDatabase());
        Assert.Equal("3307", _file.Values["Database:Port"]);
    }

    [Fact]
    public void Invalid_settings_are_not_saved()
    {
        var result = _service.SaveDatabase(Valid with { Server = " " });

        Assert.Equal("Settings.ServerRequired", result.Error.Code);
        Assert.False(File.Exists(_file.Path));
    }

    [Fact]
    public async Task Invalid_settings_are_not_tested()
    {
        var result = await _service.TestDatabaseAsync(Valid with { Port = 0 }, TestContext.Current.CancellationToken);

        Assert.Equal("Settings.PortOutOfRange", result.Error.Code);
        Assert.Empty(_tester.Calls);
    }

    [Fact]
    public async Task Test_passes_trimmed_values_to_the_provider_and_saves_nothing()
    {
        var result = await _service.TestDatabaseAsync(Valid, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(new DatabaseEndpoint("db.local", 3307, "cf", "root", "p;a\"ss"), Assert.Single(_tester.Calls));
        Assert.False(File.Exists(_file.Path));
    }

    [Fact]
    public async Task Test_failure_is_returned()
    {
        var failing = new RecordingConnectionTester(Result.Failure(new Error("Database.ConnectionFailed", "Unknown database 'cf'")));
        using var provider = new ServiceCollection().AddSingleton<IDatabaseConnectionTester>(failing).AddSettingsModule(_file).BuildServiceProvider();

        var result = await provider.GetRequiredService<ISettingsService>().TestDatabaseAsync(Valid, TestContext.Current.CancellationToken);

        Assert.Equal("Unknown database 'cf'", result.Error.Message);
    }

    [Fact]
    public void Hand_edited_bad_port_falls_back_to_default()
    {
        File.WriteAllText(_file.Path, "<ContentFactory><Database><Port>abc</Port><Server>h</Server></Database></ContentFactory>");
        _file.Load();

        Assert.Equal(3306, _service.GetDatabase().Port);
        Assert.Equal("h", _service.GetDatabase().Server);
    }

    [Fact]
    public void File_problem_is_reported()
    {
        File.WriteAllText(_file.Path, "không phải xml");
        _file.Load();

        Assert.Contains("config.xml", _service.FileProblem);
    }
}
