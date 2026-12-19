using System.IO;
using System.Reflection;
using ContentFactory.Settings.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Hosting;

namespace ContentFactory.Shell.Wpf;

public static class ShellHost
{
    private static readonly Assembly ShellAssembly = typeof(ShellHost).Assembly;

    /// <summary>config.xml sits next to the executable (the build output folder).</summary>
    public static string DefaultSettingsPath => Path.Combine(AppContext.BaseDirectory, "config.xml");

    public static HostApplicationBuilder CreateBuilder(string[] args, string? settingsPath = null)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ApplicationName = ShellAssembly.GetName().Name,
            ContentRootPath = AppContext.BaseDirectory,
        });

        var settingsFile = new XmlSettingsFile(settingsPath ?? DefaultSettingsPath);
        AddBeforeEnvironmentVariables(builder.Configuration, new XmlSettingsConfigurationSource(settingsFile));
        builder.Services.AddContentFactory(builder.Configuration, settingsFile);
        return builder;
    }

    /// <summary>Blocks until hosted services have stopped, then disposes the host. Safe to call from the UI thread.</summary>
    public static void Stop(IHost host)
    {
        Task.Run(() => host.StopAsync()).GetAwaiter().GetResult();
        host.Dispose();
    }

    // Environment variables and command-line arguments keep priority over config.xml.
    private static void AddBeforeEnvironmentVariables(IConfigurationBuilder configuration, IConfigurationSource source)
    {
        var sources = configuration.Sources;
        sources.Insert(sources.IndexOf(sources.First(s => s is EnvironmentVariablesConfigurationSource { Prefix: null or "" })), source);
    }
}
