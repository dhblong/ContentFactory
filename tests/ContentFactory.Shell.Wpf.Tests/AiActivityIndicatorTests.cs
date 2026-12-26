using ContentFactory.Ai;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class AiActivityIndicatorTests
{
    private readonly ManualClock _clock = new();
    private readonly AiActivity _activity;
    private readonly AiActivityIndicator _indicator;

    public AiActivityIndicatorTests()
    {
        _activity = new AiActivity(_clock);
        _indicator = new AiActivityIndicator(_activity, _clock);
    }

    [Fact]
    public async Task Slow_calls_show_who_is_awaited_and_for_how_long_and_hide_when_done()
    {
        var reply = new TaskCompletionSource<int>();
        var call = _activity.TrackAsync("Gemini", () => reply.Task, CancellationToken.None);
        Assert.False(_indicator.IsVisible);

        _clock.Advance(3);
        Assert.Equal((true, "Gemini đang xử lý… 3 giây"), (_indicator.IsVisible, _indicator.Text));
        _clock.Advance(62);
        Assert.Equal("Gemini trả lời chậm, app vẫn đang chờ… 1 phút 05 giây", _indicator.Text);

        reply.SetResult(1);
        await call;
        _clock.Advance(1);
        Assert.False(_indicator.IsVisible);
    }

    [Fact]
    public async Task Quick_calls_do_not_flash_and_consecutive_lots_do_not_blink()
    {
        await _activity.TrackAsync("Claude", () => Task.FromResult(1), CancellationToken.None);
        _clock.Advance(1);
        Assert.False(_indicator.IsVisible);

        var first = new TaskCompletionSource<int>();
        var call = _activity.TrackAsync("Claude", () => first.Task, CancellationToken.None);
        _clock.Advance(2);
        first.SetResult(1);
        await call;
        _ = _activity.TrackAsync("Claude", () => new TaskCompletionSource<int>().Task, CancellationToken.None);
        Assert.True(_indicator.IsVisible);
        _clock.Advance(1);
        Assert.Equal((true, "Claude đang xử lý… 1 giây"), (_indicator.IsVisible, _indicator.Text));
    }

    [Fact]
    public async Task Cancelling_ends_the_wait_even_when_the_sdk_ignores_it()
    {
        using var cancel = new CancellationTokenSource();
        var call = _activity.TrackAsync("Gemini", () => new TaskCompletionSource<int>().Task, cancel.Token);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.Null(_activity.Current);
    }
}

/// <summary>Đồng hồ chỉ chạy khi test bảo; hẹn giờ kêu theo từng giây.</summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private long _seconds;

    public override long TimestampFrequency => 1;

    public override long GetTimestamp() => _seconds;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(() => callback(state));
        timer.Change(dueTime, period);
        _timers.Add(timer);
        return timer;
    }

    public void Advance(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _seconds++;
            _timers.ForEach(t => t.Tick());
        }
    }

    private sealed class ManualTimer(Action callback) : ITimer
    {
        private bool _on;

        public void Tick()
        {
            if (_on)
            {
                callback();
            }
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _on = dueTime != Timeout.InfiniteTimeSpan;
            return true;
        }

        public void Dispose() => _on = false;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
