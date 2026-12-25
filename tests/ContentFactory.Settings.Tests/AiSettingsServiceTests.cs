using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Settings.Tests;

public sealed class AiSettingsServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;
    private readonly FakeModelCatalog _catalog = new();
    private readonly XmlSettingsFile _file;
    private readonly ServiceProvider _provider;
    private readonly IAiSettingsService _service;

    public AiSettingsServiceTests()
    {
        _file = new XmlSettingsFile(Path.Combine(_dir, "config.xml"));
        _file.Load();
        _provider = new ServiceCollection()
            .AddSingleton<IDatabaseConnectionTester>(new RecordingConnectionTester())
            .AddSettingsModule(_file)
            .AddSingleton<IAiModelCatalog>(_catalog)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _service = _provider.GetRequiredService<IAiSettingsService>();
    }

    public void Dispose()
    {
        _provider.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Nothing_saved_reads_as_empty()
    {
        Assert.Empty(_service.GetProviders());
    }

    [Fact]
    public void Saved_providers_round_trip_in_order()
    {
        AiProviderDto[] providers =
        [
            new("Gemini chính", AiProviderKind.Gemini, " g-key ", "gemini-x", "", true, true),
            new("Ollama", AiProviderKind.OpenAICompatible, "", "llama", "http://localhost:11434/v1", false, false),
        ];

        Assert.True(_service.Save(providers).IsSuccess);

        Assert.Equal(
            [
                new AiProviderDto("Gemini chính", AiProviderKind.Gemini, "g-key", "gemini-x", "", true, true),
                new AiProviderDto("Ollama", AiProviderKind.OpenAICompatible, "", "llama", "http://localhost:11434/v1", false, false),
            ],
            _service.GetProviders());
        Assert.Equal("Gemini", _file.Values["AiProviders:0:Type"]);
        Assert.Equal("true", _file.Values["AiProviders:0:IsDefault"]);
    }

    [Fact]
    public void Prices_round_trip_and_bad_prices_are_not_saved()
    {
        var priced = new AiProviderDto("a", AiProviderKind.OpenAI, "k", "m", "", true, true, 0.25m, 12);
        Assert.True(_service.Save([priced]).IsSuccess);
        Assert.Equal([priced], _service.GetProviders());
        Assert.Equal("0.25", _file.Values["AiProviders:0:InputPrice"]);

        Assert.Equal("AiSettings.PriceInvalid", _service.Save([priced with { InputPrice = -1 }]).Error.Code);
        Assert.Equal("AiSettings.PriceIncomplete", _service.Save([priced with { OutputPrice = null }]).Error.Code);
        Assert.Equal([priced], _service.GetProviders());
    }

    [Fact]
    public void Invalid_list_is_not_saved()
    {
        var result = _service.Save([new("a", AiProviderKind.OpenAI, "k", "m", "", true, false)]);

        Assert.Equal("AiSettings.DefaultRequired", result.Error.Code);
        Assert.False(File.Exists(_file.Path));
    }

    [Fact]
    public void Saving_providers_keeps_the_database_section()
    {
        _file.SaveSection("Database", new Dictionary<string, string> { ["Server"] = "h" });

        _service.Save([new("a", AiProviderKind.OpenAI, "k", "m", "", true, true)]);

        Assert.Equal("h", _file.Values["Database:Server"]);
    }

    [Fact]
    public void Hand_edited_entries_load_leniently_and_unknown_types_are_skipped()
    {
        File.WriteAllText(_file.Path, """
            <ContentFactory><AiProviders>
              <Provider><Name>x</Name><Type>Mistral</Type></Provider>
              <Provider><Name>Claude</Name><Type>claude</Type><ApiKey>k</ApiKey><Model>m</Model><Enabled>TRUE</Enabled><IsDefault>1</IsDefault></Provider>
              <Provider><Name>thiếu</Name><Type>OpenAI</Type></Provider>
            </AiProviders></ContentFactory>
            """);
        _file.Load();

        Assert.Equal(
            [
                new AiProviderDto("Claude", AiProviderKind.Claude, "k", "m", "", true, true),
                new AiProviderDto("thiếu", AiProviderKind.OpenAI, "", "", "", false, false),
            ],
            _service.GetProviders());
    }

    [Fact]
    public async Task Test_validates_the_entry_then_lists_models_without_saving()
    {
        var ok = await _service.TestAsync(new("a", AiProviderKind.DeepSeek, "k", "m", "", true, false), TestContext.Current.CancellationToken);
        var bad = await _service.TestAsync(new("b", AiProviderKind.DeepSeek, "", "m", "", true, false), TestContext.Current.CancellationToken);

        Assert.Equal(["m1", "m2"], ok.Value);
        Assert.Equal("AiSettings.ApiKeyRequired", bad.Error.Code);
        Assert.Single(_catalog.Calls);
        Assert.False(File.Exists(_file.Path));
    }

    [Fact]
    public async Task Test_does_not_require_a_model_to_be_selected()
    {
        var result = await _service.TestAsync(
            new("Gemini chính", AiProviderKind.Gemini, "gemini-key", "", "", true, false),
            TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(["m1", "m2"], result.Value);
    }

    [Fact]
    public void Contract_kinds_mirror_domain_types()
    {
        Assert.Equal(
            Enum.GetNames<ContentFactory.Settings.Domain.AiProviderType>(),
            Enum.GetNames<AiProviderKind>());
    }
}
