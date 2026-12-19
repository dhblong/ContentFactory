using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Infrastructure.Ai;

/// <summary>Lists a provider's models through its "list models" endpoint, which spends no tokens.</summary>
public sealed class AiModelCatalog(IHttpClientFactory httpClientFactory) : IAiModelCatalog
{
    public const string HttpClientName = "ContentFactory.AiProviders";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private const string ClaudeApiVersion = "2026-10-21";
    private const int MaxBodyInMessage = 200;

    public async Task<Result<IReadOnlyList<string>>> ListModelsAsync(AiProvider provider, CancellationToken cancellationToken)
    {
        using var request = BuildRequest(provider);
        var client = httpClientFactory.CreateClient(HttpClientName);
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Result.Failure<IReadOnlyList<string>>(ToError(response.StatusCode, Redact(body, provider.ApiKey)));
            }

            var models = ParseModels(provider.Type, body);
            return models is null
                ? Result.Failure<IReadOnlyList<string>>(AiCatalogErrors.BadResponse)
                : Result.Success<IReadOnlyList<string>>(models);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Result.Failure<IReadOnlyList<string>>(AiCatalogErrors.ConnectionFailed("hết thời gian chờ."));
        }
        catch (HttpRequestException ex)
        {
            return Result.Failure<IReadOnlyList<string>>(AiCatalogErrors.ConnectionFailed(Redact(ex.Message, provider.ApiKey)));
        }
    }

    private static HttpRequestMessage BuildRequest(AiProvider provider)
    {
        var uri = provider.Type switch
        {
            AiProviderType.Gemini => "https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000",
            AiProviderType.OpenAI => "https://api.openai.com/v1/models",
            AiProviderType.Claude => "https://api.anthropic.com/v1/models?limit=1000",
            AiProviderType.DeepSeek => "https://api.deepseek.com/models",
            AiProviderType.OpenAICompatible => provider.BaseUrl.TrimEnd('/') + "/models",
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider.Type, null),
        };

        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (provider.Type == AiProviderType.Gemini)
        {
            request.Headers.Add("x-goog-api-key", provider.ApiKey);
        }
        else if (provider.ApiKey.Length > 0)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", provider.ApiKey);
        }

        if (provider.Type == AiProviderType.Claude)
        {
            request.Headers.Add("anthropic-version", ClaudeApiVersion);
        }

        return request;
    }

    // Gemini: {"models":[{"name":"models/x"}]}; everyone else: {"data":[{"id":"x"}]}.
    private static List<string>? ParseModels(AiProviderType type, string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            var (array, field) = type == AiProviderType.Gemini ? ("models", "name") : ("data", "id");
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty(array, out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            return items.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String)
                .Select(item => item.GetProperty(field).GetString()!)
                .Select(name => type == AiProviderType.Gemini && name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Error ToError(HttpStatusCode status, string body) => (int)status switch
    {
        401 or 403 => AiCatalogErrors.Unauthorized((int)status),
        429 => AiCatalogErrors.RateLimited,
        _ => AiCatalogErrors.Http((int)status, body.Length <= MaxBodyInMessage ? body : body[..MaxBodyInMessage] + "…"),
    };

    private static string Redact(string text, string apiKey) =>
        apiKey.Length == 0 ? text : text.Replace(apiKey, "***", StringComparison.Ordinal);
}
