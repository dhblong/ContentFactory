using Microsoft.Extensions.Configuration;

namespace ContentFactory.Settings.Infrastructure;

public static class XmlSettingsConfiguration
{
    /// <summary>Adds config.xml as a configuration source; sources added later override it.</summary>
    public static IConfigurationBuilder AddXmlSettings(this IConfigurationBuilder builder, XmlSettingsFile file) =>
        builder.Add(new XmlSettingsConfigurationSource(file));
}

public sealed class XmlSettingsConfigurationSource(XmlSettingsFile file) : IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => new XmlSettingsConfigurationProvider(file);
}

// Reads the file once at startup; afterwards reflects saves made through the same XmlSettingsFile.
internal sealed class XmlSettingsConfigurationProvider : ConfigurationProvider
{
    private readonly XmlSettingsFile _file;

    public XmlSettingsConfigurationProvider(XmlSettingsFile file)
    {
        _file = file;
        _file.Changed += () =>
        {
            CopyValues();
            OnReload();
        };
    }

    public override void Load()
    {
        _file.Load();
        CopyValues();
    }

    private void CopyValues() => Data = new Dictionary<string, string?>(_file.Values!, StringComparer.OrdinalIgnoreCase);
}
