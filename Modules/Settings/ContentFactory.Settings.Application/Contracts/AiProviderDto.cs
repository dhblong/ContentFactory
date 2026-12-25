namespace ContentFactory.Settings.Application.Contracts;

public enum AiProviderKind
{
    Gemini,
    OpenAI,
    Claude,
    DeepSeek,
    OpenAICompatible,
}

/// <summary>Giá tính bằng USD mỗi 1 triệu token; null khi chưa nhập.</summary>
public sealed record AiProviderDto(
    string Name, AiProviderKind Kind, string ApiKey, string Model, string BaseUrl, bool Enabled, bool IsDefault, decimal? InputPrice = null, decimal? OutputPrice = null);
