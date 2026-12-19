using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Crawler.Application;

/// <summary>Crawl limits chosen by the user; <see cref="Validate"/> enforces the allowed ranges.</summary>
public sealed record CrawlOptions(int MaxPages = 500, int MaxDepth = 5, int Threads = 2, int DelayMs = 500, bool RespectRobots = true)
{
    public const int MaxPagesLimit = 10_000;
    public const int MaxDepthLimit = 20;
    public const int ThreadsLimit = 20;
    public const int DelayLimitMs = 10_000;

    public Result Validate() =>
        MaxPages is < 1 or > MaxPagesLimit ? Result.Failure(CrawlerErrors.OutOfRange("Số trang tối đa", 1, MaxPagesLimit))
        : MaxDepth is < 0 or > MaxDepthLimit ? Result.Failure(CrawlerErrors.OutOfRange("Độ sâu tối đa", 0, MaxDepthLimit))
        : Threads is < 1 or > ThreadsLimit ? Result.Failure(CrawlerErrors.OutOfRange("Số luồng", 1, ThreadsLimit))
        : DelayMs is < 0 or > DelayLimitMs ? Result.Failure(CrawlerErrors.OutOfRange("Độ trễ (ms)", 0, DelayLimitMs))
        : Result.Success();
}

/// <summary>What one request returned. <paramref name="Body"/> is read only for HTML and plain text; <paramref name="StatusCode"/> is null when no response came.</summary>
public sealed record FetchResult(int? StatusCode, string? ContentType, Uri? Location, string? Body, bool HeaderNoindex, int ElapsedMs, string? Error);

public sealed record Heading(int Level, string Text);

/// <summary>SEO facts read from one HTML page; links are absolute and normalized.</summary>
public sealed record PageAnalysis(
    string? Title,
    string? MetaDescription,
    IReadOnlyList<Heading> Headings,
    string? Canonical,
    bool MetaNoindex,
    int WordCount,
    IReadOnlyList<Uri> Links);

/// <summary>One row of the crawl: a fetched URL and what was found on it.</summary>
public sealed record CrawledPage(
    Uri Url,
    int Depth,
    int? StatusCode,
    string? Error,
    int ResponseMs,
    string? ContentType,
    string? Title,
    string? MetaDescription,
    IReadOnlyList<Heading> Headings,
    string? Canonical,
    bool Noindex,
    int WordCount,
    Uri? RedirectTo,
    IReadOnlyList<Uri> InternalLinks)
{
    public bool IsHtml => ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>A working HTML page: the only kind the title, meta, H1 and noindex checks apply to.</summary>
    public bool IsHtmlOk => StatusCode == 200 && IsHtml;
}
