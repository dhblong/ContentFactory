namespace ContentFactory.Crawler.Application;

/// <summary>Pauses and resumes a running crawl. Paused: no new request starts; requests in flight finish.</summary>
public sealed class CrawlControl
{
    private readonly Lock _lock = new();
    private TaskCompletionSource _resumed = Completed();

    public bool IsPaused { get; private set; }

    public void Pause()
    {
        lock (_lock)
        {
            if (!IsPaused)
            {
                IsPaused = true;
                _resumed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    public void Resume()
    {
        lock (_lock)
        {
            IsPaused = false;
            _resumed.TrySetResult();
        }
    }

    /// <summary>Completes at once unless paused; throws when <paramref name="ct"/> is cancelled, so Stop also ends a paused crawl.</summary>
    public Task WaitWhilePausedAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            return _resumed.Task.WaitAsync(ct);
        }
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }
}
