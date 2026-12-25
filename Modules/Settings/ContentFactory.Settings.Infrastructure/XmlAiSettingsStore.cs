using System.Globalization;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Infrastructure;

/// <summary>config.xml keys of the AI provider list; configuration exposes them as AiProviders:{i}:{Key}.</summary>
public static class AiSettingsKeys
{
    public const string Section = "AiProviders";
    public const string Item = "Provider";
    public const string Name = "Name";
    public const string Type = "Type";
    public const string ApiKey = "ApiKey";
    public const string Model = "Model";
    public const string BaseUrl = "BaseUrl";
    public const string Enabled = "Enabled";
    public const string IsDefault = "IsDefault";
    public const string InputPrice = "InputPrice";
    public const string OutputPrice = "OutputPrice";
}

internal sealed class XmlAiSettingsStore(XmlSettingsFile file) : IAiSettingsStore
{
    private const string Prefix = AiSettingsKeys.Section + ":";

    public IReadOnlyList<AiProviderDto> Read()
    {
        var values = file.Values;
        var indexes = values.Keys
            .Where(k => k.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[Prefix.Length..].Split(':'))
            .Where(parts => parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .Select(parts => int.Parse(parts[0], CultureInfo.InvariantCulture))
            .Distinct()
            .Order();

        var providers = new List<AiProviderDto>();
        foreach (var i in indexes)
        {
            string Get(string key) => values.GetValueOrDefault($"{Prefix}{i}:{key}") ?? string.Empty;

            if (!Enum.TryParse<AiProviderKind>(Get(AiSettingsKeys.Type), ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
            {
                continue;
            }

            providers.Add(new AiProviderDto(
                Get(AiSettingsKeys.Name),
                kind,
                Get(AiSettingsKeys.ApiKey),
                Get(AiSettingsKeys.Model),
                Get(AiSettingsKeys.BaseUrl),
                IsTrue(Get(AiSettingsKeys.Enabled)),
                IsTrue(Get(AiSettingsKeys.IsDefault)),
                Price(Get(AiSettingsKeys.InputPrice)),
                Price(Get(AiSettingsKeys.OutputPrice))));
        }

        return providers;
    }

    public Result Save(AiProviderList providers) =>
        file.SaveList(AiSettingsKeys.Section, AiSettingsKeys.Item, [.. providers.Items.Select(p => (IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            [AiSettingsKeys.Name] = p.Name,
            [AiSettingsKeys.Type] = p.Type.ToString(),
            [AiSettingsKeys.ApiKey] = p.ApiKey,
            [AiSettingsKeys.Model] = p.Model,
            [AiSettingsKeys.BaseUrl] = p.BaseUrl,
            [AiSettingsKeys.Enabled] = p.Enabled ? "true" : "false",
            [AiSettingsKeys.IsDefault] = p.IsDefault ? "true" : "false",
            [AiSettingsKeys.InputPrice] = p.InputPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            [AiSettingsKeys.OutputPrice] = p.OutputPrice?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
        })]);

    private static decimal? Price(string value) =>
        decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var price) ? price : null;

    private static bool IsTrue(string value) =>
        value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || value.Trim() == "1";
}
