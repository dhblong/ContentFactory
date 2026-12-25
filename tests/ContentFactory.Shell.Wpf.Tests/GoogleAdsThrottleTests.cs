using System.Net;
using System.Net.Http;
using ContentFactory.GoogleServices.Infrastructure;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class GoogleAdsThrottleTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Throttle_spaces_calls_by_1_1_seconds()
    {
        var time = new ManualTime();
        var throttle = new GoogleAdsThrottle(time, time.Delay);
        var starts = new List<DateTimeOffset>();

        for (var i = 0; i < 3; i++)
        {
            using var _ = await throttle.SendAsync(() =>
            {
                starts.Add(time.Now);
                return Task.FromResult(GoogleFakes.Json("{}"));
            }, _ct);
        }

        Assert.Equal(TimeSpan.FromSeconds(1.1), starts[1] - starts[0]);
        Assert.Equal(TimeSpan.FromSeconds(1.1), starts[2] - starts[1]);
    }

    [Fact]
    public async Task Throttle_does_not_wait_when_calls_are_already_far_apart()
    {
        var time = new ManualTime();
        var throttle = new GoogleAdsThrottle(time, time.Delay);

        using (await throttle.SendAsync(() => Task.FromResult(GoogleFakes.Json("{}")), _ct))
        {
        }

        time.Now += TimeSpan.FromSeconds(5);
        using (await throttle.SendAsync(() => Task.FromResult(GoogleFakes.Json("{}")), _ct))
        {
        }

        Assert.Empty(time.Delays);
    }

    [Fact]
    public async Task Throttle_retries_resource_exhausted_three_times()
    {
        var time = new ManualTime();
        var throttle = new GoogleAdsThrottle(time, time.Delay);
        var calls = 0;

        using var response = await throttle.SendAsync(() =>
        {
            calls++;
            return Task.FromResult(calls == 1
                ? GoogleFakes.Json("""{"error":{"status":"RESOURCE_EXHAUSTED"}}""", HttpStatusCode.BadRequest)
                : new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        }, _ct);

        Assert.Equal(4, calls);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal([TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8)], time.Delays);
    }

    [Fact]
    public async Task Throttle_returns_success_after_a_retry()
    {
        var time = new ManualTime();
        var throttle = new GoogleAdsThrottle(time, time.Delay);
        var calls = 0;

        using var response = await throttle.SendAsync(() =>
            Task.FromResult(++calls == 1 ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) : GoogleFakes.Json("{}")), _ct);

        Assert.Equal(2, calls);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
