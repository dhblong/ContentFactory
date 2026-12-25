using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using Anthropic.Services;

namespace ContentFactory.Ai;

/// <summary>Claude qua SDK Anthropic chính thức; schema JSON lấy từ lớp trả lời tương ứng.</summary>
public sealed class ClaudeJsonClient : IAiJsonClient
{
    public bool Supports(AiKind kind) => kind == AiKind.Claude;

    public async Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        var reply = await AskAsync<TReply>(model, prompt, ct);
        return reply is null ? "" : JsonSerializer.Serialize(reply, CamelCase);
    }

    // Lsi → lsi, OffTopic → offTopic…: đúng tên khóa mà các bộ đọc kết quả dùng chung chờ.
    private static readonly JsonSerializerOptions CamelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static async Task<T?> AskAsync<T>(AiModelChoice model, string prompt, CancellationToken ct)
        where T : class, new()
    {
        var client = new AnthropicClient { ApiKey = model.ApiKey };
        var response = await client.Messages.Create<T>(
            new MessageCreateParams
            {
                Model = model.Model,
                MaxTokens = 16000,
                Messages = [new UserMessageParam { Content = prompt }],
            },
            ct);

        if (response.StopReason == "refusal")
        {
            throw new AiException("Claude từ chối yêu cầu này. Hãy thử AI khác.");
        }

        return response.StopReason == "end_turn"
            ? response.Content.Select(b => b.Parsed()).OfType<T>().FirstOrDefault()
            : null;
    }
}
