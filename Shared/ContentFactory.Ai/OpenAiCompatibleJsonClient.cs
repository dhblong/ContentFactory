using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace ContentFactory.Ai;

/// <summary>OpenAI, DeepSeek và mọi máy chủ tương thích OpenAI (chat/completions, response_format json_object).</summary>
public sealed class OpenAiCompatibleJsonClient(IHttpClientFactory clients) : IAiJsonClient
{
    internal const string HttpClientName = "ContentFactory.Ai";

    public bool Supports(AiKind kind) => kind is AiKind.OpenAI or AiKind.DeepSeek or AiKind.OpenAICompatible;

    public async Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        var body = new
        {
            model = model.Model,
            messages = new[] { new { role = "user", content = prompt } },
            response_format = new { type = "json_object" },
        };
        using var request = Request(model, body);
        using var response = await clients.CreateClient(HttpClientName).SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new AiException(
                $"{model.Name} từ chối yêu cầu (HTTP {(int)response.StatusCode}): {AiJson.Redact(ErrorMessage(text), model.ApiKey)}");
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or IndexOutOfRangeException or InvalidOperationException)
        {
            return "";
        }
    }

    internal static HttpRequestMessage Request(AiModelChoice model, object body)
    {
        if (model.Kind == AiKind.OpenAICompatible && string.IsNullOrWhiteSpace(model.BaseUrl))
        {
            throw new AiException($"Chưa nhập Base URL cho {model.Name}. Vào Cài đặt → AI để nhập.");
        }

        var url = model.Kind switch
        {
            AiKind.OpenAI => "https://api.openai.com/v1/chat/completions",
            AiKind.DeepSeek => "https://api.deepseek.com/chat/completions",
            _ => $"{model.BaseUrl.TrimEnd('/')}/chat/completions",
        };
        var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrEmpty(model.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", model.ApiKey);
        }

        return request;
    }

    internal static string ErrorMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message))
                {
                    return message.GetString() ?? "";
                }

                if (error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString() ?? "";
                }
            }
        }
        catch (JsonException)
        {
            // Trả đoạn đầu phản hồi khi máy chủ không trả JSON.
        }

        return body.Length > 240 ? body[..240] : body;
    }
}
