using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContentFactory.Ai;

public static class DependencyInjection
{
    /// <summary>Bài dài kèm suy nghĩ có thể mất nhiều phút.</summary>
    internal static readonly TimeSpan TextTimeout = TimeSpan.FromMinutes(10);

    public static IServiceCollection AddAi(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<AiActivity>();
        services.AddHttpClient(OpenAiCompatibleJsonClient.HttpClientName, c => c.Timeout = TimeSpan.FromMinutes(3));
        services.AddSingleton<IAiJsonClient>(sp => new TrackedJsonClient(new GeminiJsonClient(), sp.GetRequiredService<AiActivity>()));
        services.AddSingleton<IAiJsonClient>(sp => new TrackedJsonClient(new ClaudeJsonClient(), sp.GetRequiredService<AiActivity>()));
        services.AddSingleton<IAiJsonClient>(sp => new TrackedJsonClient(
            new OpenAiCompatibleJsonClient(sp.GetRequiredService<IHttpClientFactory>()), sp.GetRequiredService<AiActivity>()));
        services.AddHttpClient(AiTextClient.HttpClientName, c => c.Timeout = TextTimeout);
        services.AddSingleton<IAiTextProvider, GeminiTextProvider>();
        services.AddSingleton<IAiTextProvider, ClaudeTextProvider>();
        services.AddSingleton<IAiTextProvider, OpenAiCompatibleTextProvider>();
        services.AddSingleton<AiTextClient>();
        services.AddSingleton<IAiTextClient>(sp => new TrackedTextClient(sp.GetRequiredService<AiTextClient>(), sp.GetRequiredService<AiActivity>()));
        return services;
    }
}
