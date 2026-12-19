using ContentFactory.Crawler.Application;

namespace ContentFactory.Crawler.Tests;

public sealed class CrawlHistoryContractsTests
{
    [Theory]
    [InlineData("https://WWW.A.com/x", "a.com")]
    [InlineData("http://a.com:8080/", "a.com")]
    [InlineData("https://shop.a.com/", "shop.a.com")]
    public void Host_key_is_lowercase_without_www(string url, string host)
    {
        Assert.Equal(host, CrawlKeys.Host(new Uri(url)));
    }

    [Fact]
    public void Url_hash_is_the_sha256_of_the_absolute_url()
    {
        var hash = CrawlKeys.UrlHash(new Uri("https://a.com/x"));

        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, CrawlKeys.UrlHash(new Uri("https://a.com/x")));
        Assert.NotEqual(hash, CrawlKeys.UrlHash(new Uri("https://a.com/y")));
        Assert.Equal(new ContentFactory.BuildingBlocks.Hashing.Sha256ContentHasher().Hash("https://a.com/x"), hash);
    }

    [Fact]
    public void Run_stats_count_issues_and_average_response()
    {
        var results = new CrawlResults();
        results.AddRange([
            CrawlResultsTests.Page("/a", title: "Same", meta: null, responseMs: 100),
            CrawlResultsTests.Page("/b", title: "same", h1: false, responseMs: 300),
            CrawlResultsTests.Page("/c", status: 404, responseMs: 50),
            CrawlResultsTests.Page("/d", status: 301, responseMs: 10),
            CrawlResultsTests.Page("/e", title: "", noindex: true, responseMs: 40),
        ]);

        var stats = CrawlRunStats.From(results);

        Assert.Equal(new CrawlRunStats(Pages: 5, AvgResponseMs: 100, Errors: 1, Redirects: 1, MissingTitle: 1, DuplicateTitle: 2, MissingMeta: 1, MissingH1: 1, Noindex: 1), stats);
    }

    [Fact]
    public void Run_stats_of_nothing_are_zero()
    {
        Assert.Equal(new CrawlRunStats(0, 0, 0, 0, 0, 0, 0, 0, 0), CrawlRunStats.From(new CrawlResults()));
    }
}
