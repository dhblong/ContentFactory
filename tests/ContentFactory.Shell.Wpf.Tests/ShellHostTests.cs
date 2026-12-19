using System.IO;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Infrastructure;
using ContentFactory.Shell.Wpf;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class ShellHostTests
{
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void User_secrets_are_not_used(string environment)
    {
        using var dir = new TempDir();
        var builder = ShellHost.CreateBuilder([$"--environment={environment}"], dir.ConfigPath);

        Assert.DoesNotContain(((IConfigurationBuilder)builder.Configuration).Sources, s => s is JsonConfigurationSource { Path: "secrets.json" });
    }

    [Fact]
    public void Config_xml_is_read_before_environment_variables()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.ConfigPath, "<ContentFactory><Database><Server><![CDATA[from-file]]></Server></Database></ContentFactory>");

        var builder = ShellHost.CreateBuilder([], dir.ConfigPath);
        var sources = ((IConfigurationBuilder)builder.Configuration).Sources.ToList();

        Assert.Equal("from-file", builder.Configuration["Database:Server"]);
        Assert.True(
            sources.FindIndex(s => s is XmlSettingsConfigurationSource) < sources.FindLastIndex(s => s is EnvironmentVariablesConfigurationSource { Prefix: null or "" }),
            "Environment variables must override config.xml.");
    }

    [Fact]
    public void Command_line_overrides_config_xml()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.ConfigPath, "<ContentFactory><Database><Server>from-file</Server></Database></ContentFactory>");

        var builder = ShellHost.CreateBuilder(["--Database:Server=from-cli"], dir.ConfigPath);

        Assert.Equal("from-cli", builder.Configuration["Database:Server"]);
    }

    [Fact]
    public void Saving_in_the_app_updates_the_running_configuration()
    {
        using var dir = new TempDir();
        using var host = ShellHost.CreateBuilder([], dir.ConfigPath).Build();

        var saved = host.Services.GetRequiredService<ISettingsService>().SaveDatabase(new DatabaseSettingsDto("db.local", 3306, "cf", "root", "pw"));

        Assert.True(saved.IsSuccess);
        Assert.Equal("db.local", host.Services.GetRequiredService<IConfiguration>()["Database:Server"]);
        Assert.Contains("<![CDATA[db.local]]>", File.ReadAllText(dir.ConfigPath));
    }

    [Fact]
    public void Default_config_path_is_next_to_the_executable()
    {
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "config.xml"), ShellHost.DefaultSettingsPath);
    }

    [Fact]
    public async Task Stop_waits_for_hosted_services_to_finish_and_disposes_the_host()
    {
        var builder = Host.CreateApplicationBuilder();
        var slow = new SlowStoppingService();
        builder.Services.AddHostedService(_ => slow);
        var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        ShellHost.Stop(host);

        Assert.True(slow.Stopped);
        Assert.Throws<ObjectDisposedException>(() => host.Services.GetService<IHostApplicationLifetime>());
    }

    private sealed class TempDir : IDisposable
    {
        private readonly string _path = Directory.CreateTempSubdirectory("cf-shell-").FullName;

        public string ConfigPath => Path.Combine(_path, "config.xml");

        public void Dispose() => Directory.Delete(_path, recursive: true);
    }

    private sealed class SlowStoppingService : IHostedService
    {
        public bool Stopped { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            await Task.Delay(200, CancellationToken.None);
            Stopped = true;
        }
    }
}
