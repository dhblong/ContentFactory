using ContentFactory.Ai;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.Services;

/// <summary>Các AI đang bật trong Cài đặt → AI, có model và API key (OpenAI-compatible chạy máy nội bộ có thể không cần key); mục mặc định đứng đầu.</summary>
public sealed class AiSettingsModelCatalog(IAiSettingsService settings) : IEnabledAiModels
{
    public IReadOnlyList<AiModelChoice> ListEnabled() =>
    [
        .. settings.GetProviders()
            .Where(p => p.Enabled
                && !string.IsNullOrWhiteSpace(p.Model)
                && (p.Kind == AiProviderKind.OpenAICompatible || !string.IsNullOrWhiteSpace(p.ApiKey)))
            .OrderByDescending(p => p.IsDefault)
            .Select(p => new AiModelChoice(p.Name, Map(p.Kind), p.ApiKey, p.Model, p.BaseUrl, p.IsDefault, p.InputPrice, p.OutputPrice)),
    ];

    private static AiKind Map(AiProviderKind kind) => kind switch
    {
        AiProviderKind.Gemini => AiKind.Gemini,
        AiProviderKind.OpenAI => AiKind.OpenAI,
        AiProviderKind.Claude => AiKind.Claude,
        AiProviderKind.DeepSeek => AiKind.DeepSeek,
        _ => AiKind.OpenAICompatible,
    };
}
