using System.Net;
using System.Text;
using System.Text.Json;

namespace ContentFactory.Ai;

/// <summary>OpenAI, DeepSeek và máy chủ tương thích OpenAI.</summary>
internal sealed class OpenAiCompatibleTextProvider(IHttpClientFactory clients) : IAiTextProvider
{
    /// <summary>Giới hạn đầu ra mà các model cũ còn nhận.</summary>
    private const int SmallOutputLimit = 8192;

    public bool Supports(AiKind kind) => kind is AiKind.OpenAI or AiKind.DeepSeek or AiKind.OpenAICompatible;

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        var (status, body, retryAfter) = await SendAsync(model, request, request.MaxOutputTokens, ct);
        if (status == HttpStatusCode.BadRequest && request.MaxOutputTokens > SmallOutputLimit && body.Contains("max_", StringComparison.Ordinal) && body.Contains("tokens", StringComparison.Ordinal))
        {
            // Model không nhận giới hạn lớn; yêu cầu bị từ chối này không tính tiền.
            (status, body, retryAfter) = await SendAsync(model, request, SmallOutputLimit, ct);
        }

        if ((int)status is < 200 or >= 300)
        {
            throw AiHttpError.Create(model, (int)status, OpenAiCompatibleJsonClient.ErrorMessage(body), retryAfter, details: body);
        }

        return Parse(model, body);
    }

    private static AiTextReply Parse(AiModelChoice model, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var choice = document.RootElement.GetProperty("choices")[0];
            var text = choice.GetProperty("message").TryGetProperty("content", out var content) ? content.GetString() ?? "" : "";
            var finish = choice.TryGetProperty("finish_reason", out var reason) ? reason.GetString() : null;
            var usage = document.RootElement.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object ? u : default;
            return new AiTextReply(
                text,
                finish switch
                {
                    "length" => AiTextStop.Truncated,
                    "content_filter" => AiTextStop.Refused,
                    _ => AiTextStop.Complete,
                },
                Tokens(usage, "prompt_tokens"),
                Tokens(usage, "completion_tokens"));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or IndexOutOfRangeException or InvalidOperationException)
        {
            throw new AiCallException(AiFailure.Rejected, $"{model.Name} trả về dữ liệu không đọc được.", inner: ex);
        }
    }

    private static long? Tokens(JsonElement usage, string name) =>
        usage.ValueKind == JsonValueKind.Object && usage.TryGetProperty(name, out var value) && value.TryGetInt64(out var tokens) ? tokens : null;

    private async Task<(HttpStatusCode Status, string Body, TimeSpan? RetryAfter)> SendAsync(AiModelChoice model, AiTextRequest request, int limit, CancellationToken ct)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = model.Model,
            ["messages"] = new[] { new { role = "system", content = request.System }, new { role = "user", content = request.User } },
            // OpenAI bỏ max_tokens ở các model suy luận; các máy chủ khác chỉ hiểu max_tokens.
            [model.Kind == AiKind.OpenAI ? "max_completion_tokens" : "max_tokens"] = limit,
        };
        using var message = OpenAiCompatibleJsonClient.Request(model, body);
        using var response = await clients.CreateClient(AiTextClient.HttpClientName).SendAsync(message, ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(ct), RetryAfter(response));
    }

    internal static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter is not { } header ? null
        : header.Delta ?? (header.Date - DateTimeOffset.UtcNow is { } wait && wait > TimeSpan.Zero ? wait : null);
}
