namespace ContentFactory.Crawler.Domain;

/// <summary>Turns links into the absolute, normalized page URLs the crawler compares and queues.</summary>
public static class CrawlUrl
{
    /// <summary>The page URL an href points to, or null for empty links, in-page anchors and non-web schemes.</summary>
    public static Uri? Resolve(Uri baseUri, string? href)
    {
        var trimmed = href?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
        {
            return null;
        }

        return Uri.TryCreate(baseUri, trimmed, out var url) && IsWeb(url) ? Normalize(url) : null;
    }

    /// <summary>Drops the fragment and the default port and lowercases the host; path and query are kept as they are.</summary>
    public static Uri Normalize(Uri url)
    {
        var builder = new UriBuilder(url)
        {
            Fragment = string.Empty,
            Host = url.Host.ToLowerInvariant(),
        };
        if (url.IsDefaultPort)
        {
            builder.Port = -1;
        }

        return builder.Uri;
    }

    internal static bool IsWeb(Uri url) =>
        url.IsAbsoluteUri && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
