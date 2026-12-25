namespace ContentFactory.Ai;

public enum AiKind
{
    Gemini,
    OpenAI,
    Claude,
    DeepSeek,
    OpenAICompatible,
}

/// <param name="InputPrice">USD mỗi 1 triệu token đầu vào do người dùng nhập; null khi chưa nhập.</param>
/// <param name="OutputPrice">USD mỗi 1 triệu token đầu ra.</param>
public sealed record AiModelChoice(string Name, AiKind Kind, string ApiKey, string Model, string BaseUrl, bool IsDefault, decimal? InputPrice = null, decimal? OutputPrice = null)
{
    public bool HasPrice => InputPrice is not null && OutputPrice is not null;

    public string Label => $"{Name} · {Model}";

    /// <summary>Không in API key: WPF dùng ToString() làm tên trợ năng của mục trong ComboBox.</summary>
    public override string ToString() => Label;
}

/// <summary>Các AI đang bật và gọi được, mục mặc định đứng đầu.</summary>
public interface IEnabledAiModels
{
    IReadOnlyList<AiModelChoice> ListEnabled();
}

/// <summary>Lỗi khi gọi AI; thông điệp đã là tiếng Việt để hiện thẳng cho người dùng và không chứa API key.</summary>
public class AiException(string message, Exception? inner = null) : Exception(message, inner);
