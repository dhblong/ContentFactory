using System.Net;
using System.Text;
using System.Text.Json;

namespace ContentFactory.Ai.Tests;

public sealed class OpenAiCompatibleJsonClientTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task OpenAi_client_uses_base_url_and_json_object_and_redacts_key_in_errors()
    {
        var handler = new Handler(_ => Reply("""{"choices":[{"message":{"content":"{\"lsi\":[\"gỗ óc chó\"]}"}}]}"""));
        var client = new OpenAiCompatibleJsonClient(new Factory(handler));
        var local = new AiModelChoice("LM Studio", AiKind.OpenAICompatible, "", "qwen3", "http://localhost:1234/v1/", false);

        var json = await client.GenerateJsonAsync<AnyReply>(local, "prompt JSON", "{}", _ct);

        Assert.Equal("""{"lsi":["gỗ óc chó"]}""", json);
        Assert.Equal("http://localhost:1234/v1/chat/completions", handler.Uri!.AbsoluteUri);
        Assert.Null(handler.Authorization);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("qwen3", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("json_object", body.RootElement.GetProperty("response_format").GetProperty("type").GetString());
        Assert.Equal("prompt JSON", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());

        var failing = new Handler(_ => Reply("""{"error":{"message":"Incorrect API key provided: sk-secret-123"}}""", HttpStatusCode.Unauthorized));
        var openAi = new AiModelChoice("OpenAI", AiKind.OpenAI, "sk-secret-123", "gpt-5", "", false);

        var error = await Assert.ThrowsAsync<AiException>(
            () => new OpenAiCompatibleJsonClient(new Factory(failing)).GenerateJsonAsync<AnyReply>(openAi, "p", "{}", _ct));

        Assert.Equal("https://api.openai.com/v1/chat/completions", failing.Uri!.AbsoluteUri);
        Assert.Equal("Bearer sk-secret-123", failing.Authorization);
        Assert.StartsWith("OpenAI từ chối yêu cầu (HTTP 401): ", error.Message);
        Assert.DoesNotContain("sk-secret-123", error.Message);
    }

    [Fact]
    public async Task Compatible_server_without_base_url_asks_for_it_and_sends_nothing()
    {
        var handler = new Handler(_ => Reply("{}"));
        var local = new AiModelChoice("LM Studio", AiKind.OpenAICompatible, "", "qwen3", "  ", false);

        var error = await Assert.ThrowsAsync<AiException>(
            () => new OpenAiCompatibleJsonClient(new Factory(handler)).GenerateJsonAsync<AnyReply>(local, "p", "{}", _ct));

        Assert.Equal("Chưa nhập Base URL cho LM Studio. Vào Cài đặt → AI để nhập.", error.Message);
        Assert.Null(handler.Uri);
    }

    [Fact]
    public async Task Deepseek_client_posts_to_deepseek_endpoint()
    {
        var handler = new Handler(_ => Reply("""{"choices":[{"message":{"content":"{}"}}]}"""));
        var model = new AiModelChoice("DeepSeek", AiKind.DeepSeek, "ds-key", "deepseek-chat", "", false);

        await new OpenAiCompatibleJsonClient(new Factory(handler)).GenerateJsonAsync<AnyReply>(model, "p", "{}", _ct);

        Assert.Equal("https://api.deepseek.com/chat/completions", handler.Uri!.AbsoluteUri);
        Assert.Equal("Bearer ds-key", handler.Authorization);
    }

    [Theory]
    [InlineData(AiKind.OpenAI, true)]
    [InlineData(AiKind.DeepSeek, true)]
    [InlineData(AiKind.OpenAICompatible, true)]
    [InlineData(AiKind.Gemini, false)]
    [InlineData(AiKind.Claude, false)]
    public void Supports_openai_family_only(AiKind kind, bool expected) =>
        Assert.Equal(expected, new OpenAiCompatibleJsonClient(new Factory(new Handler(_ => Reply("{}")))).Supports(kind));

    private static HttpResponseMessage Reply(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Uri? Uri { get; private set; }

        public string? Body { get; private set; }

        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class AnyReply;
}
