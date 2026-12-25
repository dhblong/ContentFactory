using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Messages;

namespace ContentFactory.Ai;

internal sealed class ClaudeTextProvider(IHttpClientFactory clients) : IAiTextProvider
{
    public bool Supports(AiKind kind) => kind == AiKind.Claude;

    public async Task<AiTextReply> GenerateAsync(AiModelChoice model, AiTextRequest request, CancellationToken ct)
    {
        var retryAfter = new RetryAfterReader();
        using var client = new AnthropicClient
        {
            ApiKey = model.ApiKey,
            HttpClient = clients.CreateClient(AiTextClient.HttpClientName),
            Handlers = [retryAfter],
            MaxRetries = 0,
        };
        try
        {
            // Nhận dần để bài dài không bị ngắt vì kết nối im lặng quá lâu.
            var message = await client.Messages.CreateStreaming(
                new MessageCreateParams
                {
                    Model = model.Model,
                    MaxTokens = request.MaxOutputTokens,
                    System = request.System,
                    Messages = [new UserMessageParam { Content = request.User }],
                },
                ct).Aggregate();
            return new AiTextReply(
                string.Concat(message.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text)),
                message.StopReason?.Raw() switch
                {
                    "refusal" => AiTextStop.Refused,
                    "max_tokens" or "model_context_window_exceeded" => AiTextStop.Truncated,
                    _ => AiTextStop.Complete,
                },
                message.Usage.InputTokens,
                message.Usage.OutputTokens);
        }
        catch (AnthropicApiException ex)
        {
            throw AiHttpError.Create(model, (int)ex.StatusCode, ex.ApiMessage ?? ex.Message, retryAfter.Value, ex);
        }
        catch (AnthropicServiceException ex)
        {
            // Lỗi báo giữa luồng, không có mã HTTP; thường là quá tải.
            throw new AiCallException(AiFailure.Transient, $"{model.Name} ngắt giữa chừng: {AiJson.Redact(ex.ApiMessage ?? ex.Message, model.ApiKey)}", inner: ex);
        }
        catch (AnthropicIOException ex)
        {
            throw new HttpRequestException(ex.Message, ex);
        }
    }

    /// <summary>Exception của SDK không mang header nên đọc Retry-After ngay khi phản hồi về.</summary>
    private sealed class RetryAfterReader : DelegatingHandler
    {
        public TimeSpan? Value { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            Value = OpenAiCompatibleTextProvider.RetryAfter(response);
            return response;
        }
    }
}
