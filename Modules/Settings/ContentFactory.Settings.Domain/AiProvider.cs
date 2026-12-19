using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Domain;

/// <summary>One configured AI endpoint. Several entries of the same type are allowed.</summary>
public sealed class AiProvider
{
    public const int MaxNameLength = 100;
    public const int MaxModelLength = 200;

    private AiProvider(string name, AiProviderType type, string apiKey, string model, string baseUrl, bool enabled, bool isDefault)
    {
        Name = name;
        Type = type;
        ApiKey = apiKey;
        Model = model;
        BaseUrl = baseUrl;
        Enabled = enabled;
        IsDefault = isDefault;
    }

    public string Name { get; }

    public AiProviderType Type { get; }

    public string ApiKey { get; }

    public string Model { get; }

    /// <summary>Only for <see cref="AiProviderType.OpenAICompatible"/>; empty otherwise.</summary>
    public string BaseUrl { get; }

    public bool Enabled { get; }

    public bool IsDefault { get; }

    public static Result<AiProvider> Create(string? name, AiProviderType type, string? apiKey, string? model, string? baseUrl, bool enabled, bool isDefault)
    {
        name = name?.Trim() ?? string.Empty;
        apiKey = apiKey?.Trim() ?? string.Empty;
        model = model?.Trim() ?? string.Empty;
        var compatible = type == AiProviderType.OpenAICompatible;
        baseUrl = compatible ? baseUrl?.Trim() ?? string.Empty : string.Empty;

        Error? error =
            name.Length == 0 ? AiSettingsErrors.NameRequired
            : name.Length > MaxNameLength ? AiSettingsErrors.NameTooLong(name)
            : !compatible && apiKey.Length == 0 ? AiSettingsErrors.ApiKeyRequired(name)
            : model.Length == 0 ? AiSettingsErrors.ModelRequired(name)
            : model.Length > MaxModelLength ? AiSettingsErrors.ModelTooLong(name)
            : compatible && !IsHttpUrl(baseUrl) ? AiSettingsErrors.BaseUrlInvalid(name)
            : isDefault && !enabled ? AiSettingsErrors.DisabledDefault(name)
            : null;

        return error is null
            ? Result.Success(new AiProvider(name, type, apiKey, model, baseUrl, enabled, isDefault))
            : Result.Failure<AiProvider>(error);
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
