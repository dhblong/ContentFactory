using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Reports <see cref="Pages"/>, then waits on <see cref="Gate"/> (if set) until released or stopped.</summary>
internal sealed class FakeCrawler : ICrawler
{
    public List<CrawledPage> Pages { get; } = [];

    public TaskCompletionSource? Gate { get; set; }

    public Result Outcome { get; set; } = Result.Success();

    public Uri? LastStart { get; private set; }

    public CrawlOptions? LastOptions { get; private set; }

    public CrawlControl? LastControl { get; private set; }

    public int Runs { get; private set; }

    public async Task<Result> RunAsync(
        Uri start, CrawlOptions options, Action<CrawledPage> onPage, CrawlControl control, CancellationToken ct, Action<CrawledPage, string>? onHtml = null)
    {
        Runs++;
        (LastStart, LastOptions, LastControl) = (start, options, control);
        foreach (var page in Pages)
        {
            if (page.IsHtmlOk)
            {
                onHtml?.Invoke(page, "<html></html>");
            }

            onPage(page);
        }

        if (Gate is { } gate)
        {
            try
            {
                await gate.Task.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return Result.Success();
            }
        }

        return Outcome;
    }

    public static CrawledPage Page(string path, string? title = null, int? status = 200, bool h1 = true, params string[] links) =>
        new(new Uri("https://a.com" + path), 0, status, status is null ? "Không kết nối được: x" : null, 12, "text/html", title ?? "T " + path, "M",
            h1 ? [new Heading(1, "H " + path)] : [], null, false, 50, null, [.. links.Select(l => new Uri("https://a.com" + l))]);
}
