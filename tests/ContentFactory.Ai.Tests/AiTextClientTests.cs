using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Ai.Tests;

/// <summary>Đi qua SDK thật của từng nhà cung cấp, chỉ thay phần mạng.</summary>
public sealed class AiTextClientTests
{
    private static readonly AiModelChoice Claude = new("Claude", AiKind.Claude, "sk-ant-secret", "claude-x", "", true);
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "g-secret", "gemini-x", "", true);
    private static readonly AiModelChoice OpenAi = new("OpenAI", AiKind.OpenAI, "sk-secret", "gpt-x", "", true);
    private static readonly AiModelChoice DeepSeek = new("DeepSeek", AiKind.DeepSeek, "ds-secret", "deepseek-chat", "", true);

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Server _server = new();

    [Fact]
    public async Task Claude_sends_system_and_limit_and_reads_text_stop_and_tokens()
    {
        _server.Reply(200, ClaudeStream("max_tokens"), "text/event-stream");

        var reply = await CallAsync(Claude);

        Assert.Equal(new AiTextReply("Xin chào", AiTextStop.Truncated, 12, 34), reply);
        var body = _server.Bodies.Single();
        Assert.Equal(16000, body.GetProperty("max_tokens").GetInt32());
        Assert.Contains("vai trò", body.GetProperty("system").ToString());
        Assert.Contains("viết bài", body.GetProperty("messages").ToString());
    }

    [Fact]
    public async Task Gemini_sends_system_and_limit_and_counts_thinking_as_output()
    {
        _server.Reply(200, """
            {"candidates":[{"content":{"parts":[{"text":"nghĩ","thought":true},{"text":"Xin chào"}]},"finishReason":"STOP"}],
             "usageMetadata":{"promptTokenCount":12,"candidatesTokenCount":30,"thoughtsTokenCount":4}}
            """);

        var reply = await CallAsync(Gemini);

        Assert.Equal(new AiTextReply("Xin chào", AiTextStop.Complete, 12, 34), reply);
        var body = _server.Bodies.Single();
        Assert.Equal(16000, body.GetProperty("generationConfig").GetProperty("maxOutputTokens").GetInt32());
        Assert.Equal("vai trò", body.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("MAX_TOKENS", AiTextStop.Truncated)]
    [InlineData("SAFETY", AiTextStop.Refused)]
    [InlineData("PROHIBITED_CONTENT", AiTextStop.Refused)]
    public async Task Gemini_finish_reasons(string reason, AiTextStop expected)
    {
        _server.Reply(200, $$"""{"candidates":[{"content":{"parts":[{"text":"a"}]},"finishReason":"{{reason}}"}]}""");

        Assert.Equal(expected, (await CallAsync(Gemini)).Stop);
    }

    [Fact]
    public async Task Gemini_blocked_prompt_is_refused()
    {
        _server.Reply(200, """{"promptFeedback":{"blockReason":"SAFETY"}}""");

        Assert.Equal(AiTextStop.Refused, (await CallAsync(Gemini)).Stop);
    }

    [Theory]
    [InlineData("stop", AiTextStop.Complete)]
    [InlineData("length", AiTextStop.Truncated)]
    [InlineData("content_filter", AiTextStop.Refused)]
    public async Task OpenAi_reads_text_stop_and_tokens(string reason, AiTextStop expected)
    {
        _server.Reply(200, OpenAiReply(reason));

        var reply = await CallAsync(OpenAi);

        Assert.Equal(new AiTextReply("Xin chào", expected, 12, 34), reply);
        var body = _server.Bodies.Single();
        Assert.Equal(16000, body.GetProperty("max_completion_tokens").GetInt32());
        Assert.Equal("system", body.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.False(body.TryGetProperty("response_format", out _));
    }

    [Fact]
    public async Task Server_that_rejects_a_large_limit_is_asked_again_with_a_small_one()
    {
        _server.Reply(400, """{"error":{"message":"Invalid max_tokens value, the valid range of max_tokens is [1, 8192]"}}""");
        _server.Reply(200, OpenAiReply("stop"));

        Assert.Equal("Xin chào", (await CallAsync(DeepSeek)).Text);
        Assert.Equal([16000, 8192], _server.Bodies.Select(b => b.GetProperty("max_tokens").GetInt32()));
    }

    [Fact]
    public async Task Missing_usage_is_reported_as_unknown()
    {
        _server.Reply(200, """{"choices":[{"message":{"content":"a"},"finish_reason":"stop"}]}""");

        Assert.Equal(new AiTextReply("a", AiTextStop.Complete, null, null), await CallAsync(DeepSeek));
    }

    public static TheoryData<AiKind, int, string, AiFailure> Failures()
    {
        var data = new TheoryData<AiKind, int, string, AiFailure>();
        foreach (var kind in new[] { AiKind.Claude, AiKind.Gemini, AiKind.OpenAI })
        {
            data.Add(kind, 429, "slow down", AiFailure.RateLimited);
            data.Add(kind, 500, "oops", AiFailure.Transient);
            data.Add(kind, 503, "overloaded", AiFailure.Transient);
            data.Add(kind, 401, "bad key", AiFailure.Configuration);
            data.Add(kind, 403, "no access", AiFailure.Configuration);
            data.Add(kind, 404, "no model", AiFailure.Configuration);
            data.Add(kind, 400, "bad request", AiFailure.Rejected);
        }

        data.Add(AiKind.Claude, 529, "overloaded", AiFailure.Transient);
        data.Add(AiKind.Claude, 400, "Your credit balance is too low to access the API", AiFailure.Configuration);
        data.Add(AiKind.Gemini, 400, "API key not valid. Please pass a valid API key.", AiFailure.Configuration);
        data.Add(AiKind.DeepSeek, 402, "Insufficient Balance", AiFailure.Configuration);
        return data;
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Errors_are_sorted_and_sent_only_once(AiKind kind, int status, string message, AiFailure expected)
    {
        var model = new[] { Claude, Gemini, OpenAi, DeepSeek }.Single(m => m.Kind == kind);
        _server.Reply(status, ErrorBody(status, $"{message} {model.ApiKey}"));

        var error = await Assert.ThrowsAsync<AiCallException>(() => CallAsync(model));

        Assert.Equal(expected, error.Failure);
        Assert.Contains(message, error.Message);
        Assert.DoesNotContain(model.ApiKey, error.Message);
        Assert.Single(_server.Bodies);
    }

    [Fact]
    public async Task OpenAi_exhausted_quota_is_not_a_rate_limit()
    {
        _server.Reply(429, """{"error":{"message":"You exceeded your current quota","code":"insufficient_quota"}}""");

        Assert.Equal(AiFailure.Configuration, (await Assert.ThrowsAsync<AiCallException>(() => CallAsync(OpenAi))).Failure);
    }

    [Theory]
    [InlineData(AiKind.Claude)]
    [InlineData(AiKind.OpenAI)]
    public async Task Retry_after_header_is_passed_on(AiKind kind)
    {
        _server.Reply(429, ErrorBody(429, "slow down"), retryAfter: 7);

        var error = await Assert.ThrowsAsync<AiCallException>(() => CallAsync(kind == AiKind.Claude ? Claude : OpenAi));

        Assert.Equal(TimeSpan.FromSeconds(7), error.RetryAfter);
    }

    [Fact]
    public async Task Gemini_wait_time_is_read_from_the_message()
    {
        _server.Reply(429, ErrorBody(429, "Quota exceeded. Please retry in 34.5s."));

        Assert.Equal(TimeSpan.FromSeconds(34.5), (await Assert.ThrowsAsync<AiCallException>(() => CallAsync(Gemini))).RetryAfter);
    }

    [Theory]
    [InlineData(AiKind.Claude)]
    [InlineData(AiKind.Gemini)]
    [InlineData(AiKind.OpenAI)]
    public async Task Lost_connection_can_be_retried_and_cancel_stays_a_cancel(AiKind kind)
    {
        var model = new[] { Claude, Gemini, OpenAi }.Single(m => m.Kind == kind);
        _server.Throw = new HttpRequestException("No such host");
        Assert.Equal(AiFailure.Transient, (await Assert.ThrowsAsync<AiCallException>(() => CallAsync(model))).Failure);

        _server.Throw = new TaskCanceledException("timeout");
        Assert.Equal(AiFailure.Transient, (await Assert.ThrowsAsync<AiCallException>(() => CallAsync(model))).Failure);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CallAsync(model, cancelled.Token));
    }

    private async Task<AiTextReply> CallAsync(AiModelChoice model, CancellationToken? ct = null)
    {
        var services = new ServiceCollection();
        services.AddAi();
        services.ConfigureHttpClientDefaults(b => b.ConfigurePrimaryHttpMessageHandler(() => _server));
        await using var provider = services.BuildServiceProvider();
        return await provider.GetRequiredService<IAiTextClient>().GenerateAsync(model, new AiTextRequest("vai trò", "viết bài", 16000), ct ?? _ct);
    }

    private static string OpenAiReply(string reason) =>
        $$$"""{"choices":[{"message":{"content":"Xin chào"},"finish_reason":"{{{reason}}}"}],"usage":{"prompt_tokens":12,"completion_tokens":34}}""";

    private static string ErrorBody(int status, string message) =>
        JsonSerializer.Serialize(new { type = "error", error = new { type = "some_error", code = status, status = "SOME", message } });

    private static string ClaudeStream(string stop)
    {
        string[] events =
        [
            """{"type":"message_start","message":{"id":"m","type":"message","role":"assistant","model":"claude-x","content":[],"stop_reason":null,"stop_sequence":null,"usage":{"input_tokens":12,"output_tokens":1}}}""",
            """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Xin "}}""",
            """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"chào"}}""",
            """{"type":"content_block_stop","index":0}""",
            $$$"""{"type":"message_delta","delta":{"stop_reason":"{{{stop}}}","stop_sequence":null},"usage":{"output_tokens":34}}""",
            """{"type":"message_stop"}""",
        ];
        return string.Concat(events.Select(e => $"event: {JsonDocument.Parse(e).RootElement.GetProperty("type").GetString()}\ndata: {e}\n\n"));
    }

    private sealed class Server : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _replies = [];

        public Exception? Throw { get; set; }

        public List<JsonElement> Bodies { get; } = [];

        public void Reply(int status, string body, string type = "application/json", int? retryAfter = null) => _replies.Enqueue(() =>
        {
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, type) };
            if (retryAfter is { } seconds)
            {
                response.Headers.RetryAfter = new(TimeSpan.FromSeconds(seconds));
            }

            return response;
        });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Throw is not null)
            {
                throw Throw;
            }

            Bodies.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement);
            return _replies.Dequeue()();
        }
    }
}
