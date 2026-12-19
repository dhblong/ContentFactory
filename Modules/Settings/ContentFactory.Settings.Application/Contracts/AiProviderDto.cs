namespace ContentFactory.Settings.Application.Contracts;

public enum AiProviderKind
{
    Gemini,
    OpenAI,
    Claude,
    DeepSeek,
    OpenAICompatible,
}

public sealed record AiProviderDto(string Name, AiProviderKind Kind, string ApiKey, string Model, string BaseUrl, bool Enabled, bool IsDefault);
