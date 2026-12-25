using System.Net;
using System.Net.Http;
using System.Text;
using ContentFactory.GoogleServices.Infrastructure;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Util.Store;

namespace ContentFactory.Shell.Wpf.Tests;

internal static class GoogleFakes
{
    public const string ClientJson = """
        {"installed":{"client_id":"id.apps.googleusercontent.com","client_secret":"secret","project_id":"demo"}}
        """;

    public static async Task<MemoryDataStore> CreateConnectedStoreAsync(params string[] scopes)
    {
        var store = new MemoryDataStore();
        var service = new GoogleAuthorizationService(store, new HandlerClientFactory(new RecordingHandler(_ => Json("{}"))));
        await service.ImportClientConfigurationAsync(ClientJson, "client.json", CancellationToken.None);
        await store.StoreAsync("google-user", new TokenResponse
        {
            AccessToken = "access",
            RefreshToken = "refresh",
            ExpiresInSeconds = 3600,
            IssuedUtc = DateTime.UtcNow,
            Scope = string.Join(' ', ["openid", .. scopes]),
        });
        return store;
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

internal sealed record CapturedRequest(HttpMethod Method, Uri Uri, string Body, IReadOnlyDictionary<string, string> Headers);

internal sealed class RecordingHandler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    public List<CapturedRequest> Captured { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Captured.Add(new CapturedRequest(
            request.Method,
            request.RequestUri!,
            body,
            request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase)));
        return respond(request.RequestUri!);
    }
}

internal sealed class HandlerClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

internal sealed class MemoryDataStore : IDataStore
{
    private readonly Dictionary<(Type, string), object?> _values = [];

    public Task StoreAsync<T>(string key, T value)
    {
        _values[(typeof(T), key)] = value;
        return Task.CompletedTask;
    }

    public Task DeleteAsync<T>(string key)
    {
        _values.Remove((typeof(T), key));
        return Task.CompletedTask;
    }

    public Task<T> GetAsync<T>(string key) =>
        Task.FromResult(_values.TryGetValue((typeof(T), key), out var value) ? (T)value! : default!);

    public Task ClearAsync()
    {
        _values.Clear();
        return Task.CompletedTask;
    }
}

/// <summary>Đồng hồ giả: thời gian chỉ trôi khi hàm chờ giả được gọi.</summary>
internal sealed class ManualTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 20, 0, 0, 0, TimeSpan.Zero);

    public List<TimeSpan> Delays { get; } = [];

    public override DateTimeOffset GetUtcNow() => Now;

    public Task Delay(TimeSpan delay, CancellationToken ct)
    {
        Delays.Add(delay);
        Now += delay;
        return Task.CompletedTask;
    }
}
