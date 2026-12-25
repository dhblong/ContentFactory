using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Ai;

public static class DependencyInjection
{
    /// <summary>Bài dài kèm suy nghĩ có thể mất nhiều phút.</summary>
    internal static readonly TimeSpan TextTimeout = TimeSpan.FromMinutes(10);

    public static IServiceCollection AddAi(this IServiceCollection services)
    {
        services.AddHttpClient(OpenAiCompatibleJsonClient.HttpClientName, c => c.Timeout = TimeSpan.FromMinutes(3));
        services.AddSingleton<IAiJsonClient, GeminiJsonClient>();
        services.AddSingleton<IAiJsonClient, ClaudeJsonClient>();
        services.AddSingleton<IAiJsonClient, OpenAiCompatibleJsonClient>();
        services.AddHttpClient(AiTextClient.HttpClientName, c => c.Timeout = TextTimeout);
        services.AddSingleton<IAiTextProvider, GeminiTextProvider>();
        services.AddSingleton<IAiTextProvider, ClaudeTextProvider>();
        services.AddSingleton<IAiTextProvider, OpenAiCompatibleTextProvider>();
        services.AddSingleton<IAiTextClient, AiTextClient>();
        return services;
    }
}
