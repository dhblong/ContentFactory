using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public static class DisplayNames
{
    private static readonly Dictionary<CampaignContentType, string> ContentTypes = new()
    {
        [CampaignContentType.Social] = "Social",
        [CampaignContentType.Seo] = "SEO",
        [CampaignContentType.LongForm] = "Bài dài",
    };

    private static readonly Dictionary<CampaignArticleIntent, string> Intents = new()
    {
        [CampaignArticleIntent.Learn] = "Tìm hiểu",
        [CampaignArticleIntent.Ideas] = "Tìm ý tưởng",
        [CampaignArticleIntent.Compare] = "So sánh – chọn mua",
        [CampaignArticleIntent.Buy] = "Mua ngay",
    };

    public static IReadOnlyList<KeyValuePair<CampaignArticleIntent, string>> IntentOptions { get; } = [.. Intents];

    public static string Of(CampaignArticleIntent value) => Intents[value];

    private static readonly Dictionary<CampaignState, string> States = new()
    {
        [CampaignState.Draft] = "Nháp",
        [CampaignState.Ready] = "Sẵn sàng",
        [CampaignState.Running] = "Đang chạy",
        [CampaignState.Paused] = "Tạm dừng",
        [CampaignState.Completed] = "Hoàn tất",
        [CampaignState.Cancelled] = "Đã hủy",
    };

    private static readonly Dictionary<AiProviderKind, string> AiKinds = new()
    {
        [AiProviderKind.Gemini] = "Gemini (Google)",
        [AiProviderKind.OpenAI] = "OpenAI",
        [AiProviderKind.Claude] = "Claude (Anthropic)",
        [AiProviderKind.DeepSeek] = "DeepSeek",
        [AiProviderKind.OpenAICompatible] = "Tương thích OpenAI",
    };

    public static IReadOnlyList<KeyValuePair<AiProviderKind, string>> AiKindOptions { get; } = [.. AiKinds];

    public static IReadOnlyList<KeyValuePair<CampaignContentType, string>> ContentTypeOptions { get; } = [.. ContentTypes];

    public static string Of(CampaignContentType value) => ContentTypes[value];

    public static string Of(CampaignState value) => States[value];

    public static string Of(AiProviderKind value) => AiKinds[value];
}
