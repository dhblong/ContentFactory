using ContentFactory.Settings.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace ContentFactory.Settings.Tests;

public sealed class XmlSettingsConfigurationTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Values_from_the_file_are_exposed_as_section_and_key()
    {
        var path = Path.Combine(_dir, "config.xml");
        File.WriteAllText(path, "<ContentFactory><Database><Server><![CDATA[h]]></Server></Database></ContentFactory>");

        var configuration = new ConfigurationBuilder().AddXmlSettings(new XmlSettingsFile(path)).Build();

        Assert.Equal("h", configuration["Database:Server"]);
    }

    [Fact]
    public void A_save_is_visible_without_rebuilding_and_signals_reload()
    {
        var file = new XmlSettingsFile(Path.Combine(_dir, "config.xml"));
        var configuration = new ConfigurationBuilder().AddXmlSettings(file).Build();
        var reloaded = false;
        configuration.GetReloadToken().RegisterChangeCallback(_ => reloaded = true, null);

        file.SaveSection("Database", new Dictionary<string, string> { ["Server"] = "mới" });

        Assert.Equal("mới", configuration["Database:Server"]);
        Assert.True(reloaded);
    }

    [Fact]
    public void Later_sources_override_the_file()
    {
        var file = new XmlSettingsFile(Path.Combine(_dir, "config.xml"));
        file.SaveSection("Database", new Dictionary<string, string> { ["Server"] = "file" });

        var configuration = new ConfigurationBuilder()
            .AddXmlSettings(file)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:Server"] = "env" })
            .Build();

        Assert.Equal("env", configuration["Database:Server"]);
    }
}
