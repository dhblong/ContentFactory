using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Tests;

public sealed class AiProviderRulesTests
{
    [Fact]
    public void Valid_provider_is_trimmed()
    {
        var p = AiProvider.Create(" Gemini chính ", AiProviderType.Gemini, " key \n", " gemini-x ", "http://ignored", true, true).Value;

        Assert.Equal("Gemini chính", p.Name);
        Assert.Equal("key", p.ApiKey);
        Assert.Equal("gemini-x", p.Model);
        Assert.Equal(string.Empty, p.BaseUrl);
    }

    [Theory]
    [InlineData(" ", AiProviderType.OpenAI, "k", "m", "", "AiSettings.NameRequired")]
    [InlineData("a", AiProviderType.OpenAI, " ", "m", "", "AiSettings.ApiKeyRequired")]
    [InlineData("a", AiProviderType.Claude, "k", " ", "", "AiSettings.ModelRequired")]
    [InlineData("a", AiProviderType.OpenAICompatible, "", "m", "", "AiSettings.BaseUrlInvalid")]
    [InlineData("a", AiProviderType.OpenAICompatible, "", "m", "ftp://x", "AiSettings.BaseUrlInvalid")]
    [InlineData("a", AiProviderType.OpenAICompatible, "", "m", "localhost:11434", "AiSettings.BaseUrlInvalid")]
    public void Invalid_fields_are_rejected(string name, AiProviderType type, string key, string model, string baseUrl, string code)
    {
        Assert.Equal(code, AiProvider.Create(name, type, key, model, baseUrl, true, false).Error.Code);
    }

    [Fact]
    public void Too_long_name_and_model_are_rejected()
    {
        Assert.Equal("AiSettings.NameTooLong", AiProvider.Create(new string('a', 101), AiProviderType.OpenAI, "k", "m", "", true, false).Error.Code);
        Assert.Equal("AiSettings.ModelTooLong", AiProvider.Create("a", AiProviderType.OpenAI, "k", new string('m', 201), "", true, false).Error.Code);
    }

    [Fact]
    public void Compatible_type_needs_no_key_and_keeps_its_base_url()
    {
        var p = AiProvider.Create("Ollama", AiProviderType.OpenAICompatible, "", "llama", " http://localhost:11434/v1 ", true, false);

        Assert.True(p.IsSuccess);
        Assert.Equal("http://localhost:11434/v1", p.Value.BaseUrl);
    }

    [Fact]
    public void Connection_test_allows_no_model_but_still_validates_key()
    {
        var valid = AiProvider.CreateForConnectionTest("Gemini", AiProviderType.Gemini, "key", "");
        var missingKey = AiProvider.CreateForConnectionTest("Gemini", AiProviderType.Gemini, "", "");

        Assert.True(valid.IsSuccess);
        Assert.Equal("AiSettings.ApiKeyRequired", missingKey.Error.Code);
    }

    [Fact]
    public void Errors_name_the_entry()
    {
        Assert.Contains("Claude phụ", AiProvider.Create("Claude phụ", AiProviderType.Claude, "", "m", "", true, false).Error.Message);
    }

    [Fact]
    public void Disabled_entry_cannot_be_default()
    {
        Assert.Equal("AiSettings.DisabledDefault", AiProvider.Create("a", AiProviderType.OpenAI, "k", "m", "", false, true).Error.Code);
    }

    [Fact]
    public void Names_must_be_unique_ignoring_case_and_spaces()
    {
        var result = AiProviderList.Create([P("Gemini", isDefault: true), P(" gemini ")]);

        Assert.Equal("AiSettings.DuplicateName", result.Error.Code);
    }

    [Fact]
    public void Enabled_entries_need_exactly_one_default()
    {
        Assert.Equal("AiSettings.DefaultRequired", AiProviderList.Create([P("a"), P("b")]).Error.Code);
        Assert.Equal("AiSettings.MultipleDefaults", AiProviderList.Create([P("a", isDefault: true), P("b", isDefault: true)]).Error.Code);
        Assert.True(AiProviderList.Create([P("a", isDefault: true), P("b")]).IsSuccess);
    }

    [Fact]
    public void Empty_or_all_disabled_lists_need_no_default()
    {
        Assert.True(AiProviderList.Create([]).IsSuccess);
        Assert.True(AiProviderList.Create([P("a", enabled: false)]).IsSuccess);
    }

    private static AiProvider P(string name, bool enabled = true, bool isDefault = false) =>
        AiProvider.Create(name, AiProviderType.OpenAI, "k", "m", "", enabled, isDefault).Value;
}
