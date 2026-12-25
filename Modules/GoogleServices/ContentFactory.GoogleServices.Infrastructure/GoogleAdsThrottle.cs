using System.Net;

namespace ContentFactory.GoogleServices.Infrastructure;

/// <summary>
/// Keyword Planner cho phép khoảng 1 lệnh/giây mỗi tài khoản: các lệnh chạy lần lượt, cách nhau ≥ 1,1 s,
/// và khi Google báo quá tải (HTTP 429 / RESOURCE_EXHAUSTED) thì thử lại sau 2, 4, 8 s.
/// </summary>
public sealed class GoogleAdsThrottle(TimeProvider time, Func<TimeSpan, CancellationToken, Task>? delay = null) : IDisposable
{
    public static readonly TimeSpan MinSpacing = TimeSpan.FromSeconds(1.1);
    private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? ((wait, ct) => Task.Delay(wait, time, ct));
    private DateTimeOffset? _lastStart;

    public async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(send);
        await _gate.WaitAsync(ct);
        try
        {
            var response = await SendSpacedAsync(send, ct);
            foreach (var retryDelay in RetryDelays)
            {
                if (!await IsRateLimitedAsync(response, ct))
                {
                    return response;
                }

                response.Dispose();
                await _delay(retryDelay, ct);
                response = await SendSpacedAsync(send, ct);
            }

            return response;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<HttpResponseMessage> SendSpacedAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        if (_lastStart is { } last)
        {
            var wait = last + MinSpacing - time.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await _delay(wait, ct);
            }
        }

        _lastStart = time.GetUtcNow();
        return await send();
    }

    private static async Task<bool> IsRateLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            return true;
        }

        if (response.IsSuccessStatusCode)
        {
            return false;
        }

        await response.Content.LoadIntoBufferAsync(ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        return body.Contains("RESOURCE_EXHAUSTED", StringComparison.Ordinal);
    }
}
