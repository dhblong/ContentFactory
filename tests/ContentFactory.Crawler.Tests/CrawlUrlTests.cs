using ContentFactory.Crawler.Domain;

namespace ContentFactory.Crawler.Tests;

public sealed class CrawlUrlTests
{
    [Theory]
    [InlineData("https://a.com/blog/x", "../y", "https://a.com/y")]
    [InlineData("https://a.com/blog/", "?p=2", "https://a.com/blog/?p=2")]
    [InlineData("https://a.com/", "//a.com/z#top", "https://a.com/z")]
    [InlineData("https://a.com/", "  /trim  ", "https://a.com/trim")]
    [InlineData("https://A.com:443/x#f", "", null)]
    [InlineData("https://a.com/", null, null)]
    public void Resolve_makes_absolute_normalized_urls(string page, string? href, string? expected)
    {
        Assert.Equal(expected, CrawlUrl.Resolve(new Uri(page), href)?.AbsoluteUri);
    }

    [Theory]
    [InlineData("mailto:a@b.c")]
    [InlineData("tel:123")]
    [InlineData("javascript:void(0)")]
    [InlineData("#top")]
    [InlineData("ftp://a.com/f")]
    public void Resolve_skips_non_page_links(string href)
    {
        Assert.Null(CrawlUrl.Resolve(new Uri("https://a.com/"), href));
    }

    [Fact]
    public void Normalize_drops_fragment_default_port_and_lowercases_host()
    {
        Assert.Equal("https://a.com/P?q=1", CrawlUrl.Normalize(new Uri("https://A.COM:443/P?q=1#x")).AbsoluteUri);
        Assert.Equal("http://a.com:8080/", CrawlUrl.Normalize(new Uri("http://a.com:8080/#x")).AbsoluteUri);
    }

    [Theory]
    [InlineData("https://a.com/x", true)]
    [InlineData("http://a.com/x", true)]
    [InlineData("https://www.a.com/x", true)]
    [InlineData("https://b.com/x", false)]
    [InlineData("https://sub.a.com/x", false)]
    [InlineData("ftp://a.com/x", false)]
    public void Scope_treats_www_as_same_host_and_rejects_others(string url, bool expected)
    {
        Assert.Equal(expected, new CrawlScope(new Uri("https://www.a.com/")).Contains(new Uri(url)));
    }
}
