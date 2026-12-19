using ContentFactory.Settings.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace ContentFactory.Settings.Tests;

public sealed class XmlSettingsListTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;

    private string ConfigPath => Path.Combine(_dir, "config.xml");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void List_items_round_trip_as_indexed_keys()
    {
        var file = Open();

        Assert.True(file.SaveList("AiProviders", "Provider", [Item(("Name", "Gemini ]]> chính"), ("Type", "Gemini")), Item(("Name", "Claude 🎯"))]).IsSuccess);

        var values = Open().Values;
        Assert.Equal("Gemini ]]> chính", values["AiProviders:0:Name"]);
        Assert.Equal("Gemini", values["AiProviders:0:Type"]);
        Assert.Equal("Claude 🎯", values["AiProviders:1:Name"]);
        Assert.Contains("<Provider>", File.ReadAllText(ConfigPath));
        Assert.Contains("<![CDATA[Claude 🎯]]>", File.ReadAllText(ConfigPath));
    }

    [Fact]
    public void Saving_fewer_items_removes_the_rest()
    {
        var file = Open();
        file.SaveList("AiProviders", "Provider", [Item(("Name", "a")), Item(("Name", "b"))]);

        file.SaveList("AiProviders", "Provider", [Item(("Name", "c"))]);

        var values = Open().Values;
        Assert.Equal("c", values["AiProviders:0:Name"]);
        Assert.False(values.ContainsKey("AiProviders:1:Name"));
    }

    [Fact]
    public void Empty_list_clears_the_items()
    {
        var file = Open();
        file.SaveList("AiProviders", "Provider", [Item(("Name", "a"))]);

        Assert.True(file.SaveList("AiProviders", "Provider", []).IsSuccess);

        Assert.DoesNotContain(Open().Values.Keys, k => k.StartsWith("AiProviders:", StringComparison.Ordinal));
    }

    [Fact]
    public void List_and_plain_sections_do_not_overwrite_each_other()
    {
        var file = Open();
        file.SaveSection("Database", new Dictionary<string, string> { ["Server"] = "h" });
        file.SaveList("AiProviders", "Provider", [Item(("Name", "a"))]);
        file.SaveSection("Database", new Dictionary<string, string> { ["Port"] = "3307" });

        var values = Open().Values;
        Assert.Equal("h", values["Database:Server"]);
        Assert.Equal("3307", values["Database:Port"]);
        Assert.Equal("a", values["AiProviders:0:Name"]);
    }

    [Fact]
    public void Invalid_characters_in_an_item_reject_the_whole_list()
    {
        var file = Open();
        file.SaveList("AiProviders", "Provider", [Item(("Name", "giữ"))]);
        var before = File.ReadAllText(ConfigPath);

        var result = file.SaveList("AiProviders", "Provider", [Item(("Name", "ok")), Item(("ApiKey", "a\0b"))]);

        Assert.Equal("Settings.InvalidCharacters", result.Error.Code);
        Assert.Contains("AiProviders:1:ApiKey", result.Error.Message);
        Assert.Equal(before, File.ReadAllText(ConfigPath));
    }

    [Fact]
    public void Configuration_exposes_list_items_after_a_save()
    {
        var file = new XmlSettingsFile(ConfigPath);
        var configuration = new ConfigurationBuilder().AddXmlSettings(file).Build();

        file.SaveList("AiProviders", "Provider", [Item(("Name", "a")), Item(("Name", "b"))]);

        Assert.Equal(["a", "b"], configuration.GetSection("AiProviders").GetChildren().Select(c => c["Name"]));
    }

    private XmlSettingsFile Open()
    {
        var file = new XmlSettingsFile(ConfigPath);
        file.Load();
        return file;
    }

    private static IReadOnlyDictionary<string, string> Item(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value);
}
