namespace ContentFactory.Crawler.Application;

public interface IPageFetcher
{
    /// <summary>Fetches one URL without following redirects. Network failures come back as <see cref="FetchResult.Error"/>, not exceptions.</summary>
    Task<FetchResult> FetchAsync(Uri url, CancellationToken ct);
}
