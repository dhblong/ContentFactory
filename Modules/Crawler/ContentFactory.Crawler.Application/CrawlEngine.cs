using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Crawler.Domain;

namespace ContentFactory.Crawler.Application;

/// <summary>
/// Breadth-first crawl of one website: at most <see cref="CrawlOptions.Threads"/> requests at a time, each worker
/// waiting <see cref="CrawlOptions.DelayMs"/> after its request. Every URL is fetched once; redirects are recorded
/// and their in-scope target queued at the same depth.
/// </summary>
public sealed class CrawlEngine(IPageFetcher fetcher, IHtmlAnalyzer analyzer) : ICrawler
{
    public const string UserAgent = "ContentFactoryBot";

    public async Task<Result> RunAsync(
        Uri start, CrawlOptions options, Action<CrawledPage> onPage, CrawlControl control, CancellationToken ct, Action<CrawledPage, string>? onHtml = null)
    {
        var valid = options.Validate();
        if (valid.IsFailure)
        {
            return valid;
        }

        try
        {
            var startUrl = CrawlUrl.Normalize(start);
            var robots = options.RespectRobots ? await LoadRobotsAsync(startUrl, ct) : RobotsRules.AllowAll;
            if (!robots.IsAllowed(startUrl))
            {
                return Result.Failure(CrawlerErrors.StartBlocked);
            }

            var run = new Run(this, options, new CrawlScope(startUrl), robots, onPage, onHtml, control, ct);
            run.Enqueue(startUrl, 0);
            await Task.WhenAll(Enumerable.Range(0, options.Threads).Select(_ => Task.Run(run.WorkAsync, CancellationToken.None)));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Stopped by the user: the pages already reported stand.
        }

        return Result.Success();
    }

    private async Task<RobotsRules> LoadRobotsAsync(Uri start, CancellationToken ct)
    {
        // robots.txt is often redirected (http → https, bare → www); follow a few hops like search engines do.
        var url = new Uri(start, "/robots.txt");
        for (var hop = 0; hop <= MaxRobotsRedirects; hop++)
        {
            var result = await fetcher.FetchAsync(url, ct);
            if (result is { StatusCode: >= 300 and < 400, Location: { } next })
            {
                url = next;
                continue;
            }

            return result is { StatusCode: 200, Body: { } text } ? RobotsRules.Parse(text, UserAgent) : RobotsRules.AllowAll;
        }

        return RobotsRules.AllowAll;
    }

    private const int MaxRobotsRedirects = 5;

    private sealed class Run(
        CrawlEngine engine,
        CrawlOptions options,
        CrawlScope scope,
        RobotsRules robots,
        Action<CrawledPage> onPage,
        Action<CrawledPage, string>? onHtml,
        CrawlControl control,
        CancellationToken ct)
    {
        private readonly Lock _lock = new();
        private readonly Queue<(Uri Url, int Depth)> _pending = new();
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        // Woken whenever work is queued or a worker finishes, so idle workers re-check the queue.
        private readonly SemaphoreSlim _signal = new(0);
        private int _claimed;
        private int _active;
        private bool _done;

        public void Enqueue(Uri url, int depth)
        {
            lock (_lock)
            {
                if (!_seen.Add(url.AbsoluteUri))
                {
                    return;
                }

                _pending.Enqueue((url, depth));
            }

            _signal.Release();
        }

        public async Task WorkAsync()
        {
            while (true)
            {
                await control.WaitWhilePausedAsync(ct);
                if (TryClaim() is not { } item)
                {
                    if (IsFinished())
                    {
                        return;
                    }

                    await _signal.WaitAsync(ct);
                    continue;
                }

                try
                {
                    var (page, html) = await CrawlAsync(item.Url, item.Depth);

                    // After Stop nothing more is reported, even a page whose request finished anyway.
                    ct.ThrowIfCancellationRequested();
                    if (html is not null && onHtml is not null)
                    {
                        try
                        {
                            onHtml(page, html);
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            // The listener's problem: the page itself is still reported.
                        }
                    }

                    onPage(page);
                    if (options.DelayMs > 0)
                    {
                        await Task.Delay(options.DelayMs, ct);
                    }
                }
                finally
                {
                    lock (_lock)
                    {
                        _active--;
                    }

                    _signal.Release();
                }
            }
        }

        private (Uri Url, int Depth)? TryClaim()
        {
            lock (_lock)
            {
                if (_done || _claimed >= options.MaxPages || _pending.Count == 0)
                {
                    return null;
                }

                _claimed++;
                _active++;
                return _pending.Dequeue();
            }
        }

        private bool IsFinished()
        {
            lock (_lock)
            {
                if (_active == 0 && (_pending.Count == 0 || _claimed >= options.MaxPages))
                {
                    _done = true;
                }

                if (!_done)
                {
                    return false;
                }
            }

            // Wake every other waiting worker so it sees the run is over.
            _signal.Release(options.Threads);
            return true;
        }

        // The HTML is returned only for a working, readable HTML page.
        private async Task<(CrawledPage Page, string? Html)> CrawlAsync(Uri url, int depth)
        {
            FetchResult fetched;
            try
            {
                fetched = await engine.Fetch(url, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fetched = new FetchResult(null, null, null, null, false, 0, ex.Message);
            }

            var redirect = fetched.StatusCode is >= 300 and < 400 && fetched.Location is { } location ? CrawlUrl.Normalize(location) : null;
            if (redirect is not null && scope.Contains(redirect) && robots.IsAllowed(redirect))
            {
                Enqueue(redirect, depth);
            }

            var page = new CrawledPage(url, depth, fetched.StatusCode, fetched.Error, fetched.ElapsedMs, fetched.ContentType,
                null, null, [], null, fetched.HeaderNoindex, 0, redirect, []);
            if (!page.IsHtml || fetched.Body is null)
            {
                return (page, null);
            }

            PageAnalysis analysis;
            try
            {
                analysis = engine.Analyze(url, fetched.Body);
            }
            catch (Exception ex)
            {
                // One malformed page must not end the crawl.
                return (page with { Error = $"Không đọc được HTML: {ex.Message}" }, null);
            }

            List<Uri> internalLinks = [.. analysis.Links.Select(CrawlUrl.Normalize).Where(scope.Contains).DistinctBy(l => l.AbsoluteUri)];
            if (depth < options.MaxDepth)
            {
                foreach (var link in internalLinks.Where(robots.IsAllowed))
                {
                    Enqueue(link, depth + 1);
                }
            }

            var analysed = page with
            {
                Title = analysis.Title,
                MetaDescription = analysis.MetaDescription,
                Headings = analysis.Headings,
                Canonical = analysis.Canonical,
                Noindex = fetched.HeaderNoindex || analysis.MetaNoindex,
                WordCount = analysis.WordCount,
                InternalLinks = internalLinks,
            };
            return (analysed, analysed.IsHtmlOk ? fetched.Body : null);
        }
    }

    private Task<FetchResult> Fetch(Uri url, CancellationToken ct) => fetcher.FetchAsync(url, ct);

    private PageAnalysis Analyze(Uri url, string html) => analyzer.Analyze(url, html);
}
