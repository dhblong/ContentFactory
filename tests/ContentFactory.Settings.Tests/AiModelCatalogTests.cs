using System.Net;
using System.Text;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Domain;
using ContentFactory.Settings.Infrastructure;
using ContentFactory.Settings.Infrastructure.Ai;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Settings.Tests;

public sealed class AiModelCatalogTests : IDisposable
{
    private const string Key = "sk-secret-123";
    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;
    private readonly StubHandler _handler = new();
    private readonly ServiceProvider _provider;
    private readonly IAiModelCatalog _catalog;

    public AiModelCatalogTests()
    {
        var file = new XmlSettingsFile(Path.Combine(_dir, "config.xml"));
        var services = new ServiceCollection()
            .AddSingleton<IDatabaseConnectionTester>(new RecordingConnectionTester())
            .AddSettingsModule(file);
        services.AddHttpClient(AiModelCatalog.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _handler);
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _catalog = _provider.GetRequiredService<IAiModelCatalog>();
    }

    public void Dispose()
    {
        _provider.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public async Task Gemini_sends_the_key_in_a_header_and_strips_the_models_prefix()
    {
        _handler.Respond(HttpStatusCode.OK, """{"models":[{"name":"models/gemini-a"},{"name":"models/gemini-b"}]}""");

        var result = await List(AiProviderType.Gemini);

        Assert.Equal(["gemini-a", "gemini-b"], result.Value);
        var request = _handler.Requests.Single();
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models?pageSize=1000", request.Uri);
        Assert.Equal(Key, request.Headers["x-goog-api-key"]);
        Assert.DoesNotContain(Key, request.Uri);
        Assert.False(request.Headers.ContainsKey("Authorization"));
    }

    [Fact]
    public async Task OpenAI_uses_bearer_auth()
    {
        _handler.Respond(HttpStatusCode.OK, """{"object":"list","data":[{"id":"gpt-a"},{"id":"gpt-b"}]}""");

        var result = await List(AiProviderType.OpenAI);

        Assert.Equal(["gpt-a", "gpt-b"], result.Value);
        Assert.Equal("https://api.openai.com/v1/models", _handler.Requests.Single().Uri);
        Assert.Equal($"Bearer {Key}", _handler.Requests.Single().Headers["Authorization"]);
    }

    [Fact]
    public async Task Claude_sends_bearer_auth_and_the_api_version()
    {
        _handler.Respond(HttpStatusCode.OK, """{"data":[{"id":"claude-a","type":"model"}],"has_more":false}""");

        var result = await List(AiProviderType.Claude);

        Assert.Equal(["claude-a"], result.Value);
        var request = _handler.Requests.Single();
        Assert.Equal("https://api.anthropic.com/v1/models?limit=1000", request.Uri);
        Assert.Equal($"Bearer {Key}", request.Headers["Authorization"]);
        Assert.Equal("2026-10-21", request.Headers["anthropic-version"]);
    }

    [Fact]
    public async Task DeepSeek_uses_its_own_base_url()
    {
        _handler.Respond(HttpStatusCode.OK, """{"data":[{"id":"deepseek-flash"}]}""");

        Assert.Equal(["deepseek-flash"], (await List(AiProviderType.DeepSeek)).Value);
        Assert.Equal("https://api.deepseek.com/models", _handler.Requests.Single().Uri);
    }

    [Theory]
    [InlineData("http://localhost:11434/v1", "http://localhost:11434/v1/models")]
    [InlineData("http://localhost:11434/v1/", "http://localhost:11434/v1/models")]
    [InlineData("https://openrouter.ai/api/v1", "https://openrouter.ai/api/v1/models")]
    public async Task Compatible_joins_models_to_the_base_url(string baseUrl, string expected)
    {
        _handler.Respond(HttpStatusCode.OK, """{"data":[{"id":"llama"}]}""");

        await List(AiProviderType.OpenAICompatible, baseUrl: baseUrl);

        Assert.Equal(expected, _handler.Requests.Single().Uri);
    }

    [Fact]
    public async Task Compatible_without_a_key_sends_no_auth_header()
    {
        _handler.Respond(HttpStatusCode.OK, """{"data":[{"id":"llama"}]}""");

        await List(AiProviderType.OpenAICompatible, key: "", baseUrl: "http://localhost:11434/v1");

        Assert.False(_handler.Requests.Single().Headers.ContainsKey("Authorization"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "AiSettings.Unauthorized", "API key không hợp lệ")]
    [InlineData(HttpStatusCode.Forbidden, "AiSettings.Unauthorized", "API key không hợp lệ")]
    [InlineData((HttpStatusCode)429, "AiSettings.RateLimited", "giới hạn tốc độ")]
    [InlineData(HttpStatusCode.InternalServerError, "AiSettings.HttpError", "Lỗi HTTP 500")]
    public async Task Http_errors_are_explained(HttpStatusCode status, string code, string text)
    {
        _handler.Respond(status, """{"error":"boom"}""");

        var result = await List(AiProviderType.OpenAI);

        Assert.Equal(code, result.Error.Code);
        Assert.Contains(text, result.Error.Message);
    }

    [Fact]
    public async Task An_echoed_key_never_reaches_the_message()
    {
        _handler.Respond(HttpStatusCode.BadRequest, $$"""{"error":"invalid key {{Key}} supplied"}""");

        var result = await List(AiProviderType.OpenAI);

        Assert.DoesNotContain(Key, result.Error.Message);
        Assert.Contains("***", result.Error.Message);
    }

    [Fact]
    public async Task Long_error_bodies_are_cut()
    {
        _handler.Respond(HttpStatusCode.BadGateway, new string('x', 1000));

        var result = await List(AiProviderType.OpenAI);

        Assert.True(result.Error.Message.Length < 300);
    }

    [Fact]
    public async Task Network_failure_and_timeout_are_reported()
    {
        _handler.Throw(new HttpRequestException("No such host"));
        var network = await List(AiProviderType.OpenAI);
        _handler.Throw(new TaskCanceledException("timeout", new TimeoutException()));
        var timeout = await List(AiProviderType.OpenAI);

        Assert.Equal("AiSettings.ConnectionFailed", network.Error.Code);
        Assert.Contains("Không kết nối được", network.Error.Message);
        Assert.Equal("AiSettings.ConnectionFailed", timeout.Error.Code);
        Assert.Contains("hết thời gian chờ", timeout.Error.Message);
    }

    [Fact]
    public async Task Unexpected_json_is_a_bad_response()
    {
        _handler.Respond(HttpStatusCode.OK, "<html>not json</html>");

        Assert.Equal("AiSettings.BadResponse", (await List(AiProviderType.OpenAI)).Error.Code);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_swallowed()
    {
        _handler.Respond(HttpStatusCode.OK, """{"data":[]}""");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _catalog.ListModelsAsync(Provider(AiProviderType.OpenAI, Key, ""), cts.Token));
    }

    private Task<BuildingBlocks.Results.Result<IReadOnlyList<string>>> List(AiProviderType type, string key = Key, string baseUrl = "") =>
        _catalog.ListModelsAsync(Provider(type, key, baseUrl), TestContext.Current.CancellationToken);

    private static AiProvider Provider(AiProviderType type, string key, string baseUrl) =>
        AiProvider.Create("p", type, key, "m", baseUrl, true, true).Value;

    private sealed class StubHandler : HttpMessageHandler
    {
        private Func<HttpResponseMessage> _next = () => new HttpResponseMessage(HttpStatusCode.OK);

        public List<(string Uri, Dictionary<string, string> Headers)> Requests { get; } = [];

        public void Respond(HttpStatusCode status, string body) =>
            _next = () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        public void Throw(Exception exception) => _next = () => throw exception;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add((request.RequestUri!.ToString(), request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value))));
            return Task.FromResult(_next());
        }
    }
}
