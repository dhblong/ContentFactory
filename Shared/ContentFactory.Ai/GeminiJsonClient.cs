using System.Text.Json.Nodes;
using Google.GenAI;
using Google.GenAI.Types;

namespace ContentFactory.Ai;

public sealed class GeminiJsonClient : IAiJsonClient
{
    public bool Supports(AiKind kind) => kind == AiKind.Gemini;

    public async Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        using var client = new Client(apiKey: model.ApiKey);
        var response = await client.Models.GenerateContentAsync(
            model.Model,
            prompt,
            new GenerateContentConfig
            {
                ResponseMimeType = "application/json",
                ResponseJsonSchema = JsonNode.Parse(schema),
            },
            ct);
        return response.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text ?? "";
    }
}
