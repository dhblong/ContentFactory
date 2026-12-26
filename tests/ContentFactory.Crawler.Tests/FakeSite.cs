using System.Collections.Concurrent;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Crawler.Tests;

/// <summary>An in-memory website: fetcher and analyzer in one. Pages are HTML whose links are listed directly.</summary>
internal sealed class FakeSite : IPageFetcher, IHtmlAnalyzer
{
    private readonly Dictionary<string, FetchResult> _responses = [];
    private readonly Dictionary<string, string[]> _links = [];
    private int _inFlight;

    public ConcurrentQueue<string> Fetched { get; } = new();

    public int MaxInFlight { get; private set; }

    /// <summary>Pages linked from the start page answer only once this many are in flight, so the overlap does not depend on machine load.</summary>
    public int HoldUntilInFlight { get; init; }

    private readonly TaskCompletionSource _overlapped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public FakeSite Page(string url, params string[] links)
    {
        _responses[url] = new FetchResult(200, "text/html; charset=utf-8", null, "<html/>", false, 5, null);
        _links[url] = links;
        return this;
    }

    public FakeSite Respond(string url, FetchResult result)
    {
        _responses[url] = result;
        return this;
    }

    public FakeSite Redirect(string url, string location) =>
        Respond(url, new FetchResult(301, null, new Uri(location), null, false, 5, null));

    public FakeSite Robots(string text) =>
        Respond(new Uri(new Uri(_responses.Keys.FirstOrDefault() ?? "https://a.com/"), "/robots.txt").AbsoluteUri,
            new FetchResult(200, "text/plain", null, text, false, 1, null));

    public async Task<FetchResult> FetchAsync(Uri url, CancellationToken ct)
    {
        var isRobots = url.AbsolutePath == "/robots.txt";
        if (!isRobots)
        {
            Fetched.Enqueue(url.AbsoluteUri);
        }

        lock (_links)
        {
            _inFlight++;
            MaxInFlight = Math.Max(MaxInFlight, _inFlight);
            if (_inFlight >= HoldUntilInFlight)
            {
                _overlapped.TrySetResult();
            }
        }

        try
        {
            await Task.Yield();
            if (HoldUntilInFlight > 0 && url.AbsolutePath != "/")
            {
                await _overlapped.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            }

            return _responses.TryGetValue(url.AbsoluteUri, out var result)
                ? result
                : new FetchResult(404, "text/html", null, isRobots ? null : "<html/>", false, 1, null);
        }
        finally
        {
            lock (_links)
            {
                _inFlight--;
            }
        }
    }

    public HashSet<string> BrokenHtml { get; } = [];

    public PageAnalysis Analyze(Uri pageUrl, string html) => BrokenHtml.Contains(pageUrl.AbsoluteUri)
        ? throw new InvalidOperationException("parser boom")
        :
        new("T " + pageUrl.AbsolutePath, null, [], null, false, 1,
            [.. (_links.GetValueOrDefault(pageUrl.AbsoluteUri) ?? []).Select(l => new Uri(pageUrl, l))]);
}
