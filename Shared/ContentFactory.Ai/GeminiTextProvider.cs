using Google.GenAI;
using Google.GenAI.Types;

namespace ContentFactory.Ai;

internal sealed class GeminiTextProvider(IHttpClientFactory clients) : IAiTextProvider
{
    public bool Supports(AiKind kind) => kind == AiKind.Gemini;

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        using var client = new Client(
            apiKey: model.ApiKey,
            // Không đặt RetryOptions: SDK chỉ gọi đúng một lần.
            httpOptions: new HttpOptions { Timeout = (int)DependencyInjection.TextTimeout.TotalMilliseconds },
            clientOptions: new ClientOptions { HttpClientFactory = () => clients.CreateClient(AiTextClient.HttpClientName) });
        try
        {
            var response = await client.Models.GenerateContentAsync(
                model.Model,
                request.User,
                new GenerateContentConfig
                {
                    SystemInstruction = new Content { Parts = [new Part { Text = request.System }] },
                    MaxOutputTokens = request.MaxOutputTokens,
                },
                ct);
            var candidate = response.Candidates?.FirstOrDefault();
            var usage = response.UsageMetadata;
            var finish = candidate?.FinishReason?.ToString();
            return new AiTextReply(
                string.Concat(candidate?.Content?.Parts?.Where(p => p.Thought != true).Select(p => p.Text) ?? []),
                candidate is null ? AiTextStop.Refused : finish switch
                {
                    "MAX_TOKENS" => AiTextStop.Truncated,
                    "SAFETY" or "RECITATION" or "BLOCKLIST" or "PROHIBITED_CONTENT" or "SPII" or "LANGUAGE" or "MODEL_ARMOR" => AiTextStop.Refused,
                    _ => AiTextStop.Complete,
                },
                usage?.PromptTokenCount,
                usage?.CandidatesTokenCount is null && usage?.ThoughtsTokenCount is null ? null : (usage.CandidatesTokenCount ?? 0) + (usage.ThoughtsTokenCount ?? 0));
        }
        catch (ApiException ex)
        {
            throw AiHttpError.Create(model, (int)ex.StatusCode, ex.Message, inner: ex);
        }
    }
}
