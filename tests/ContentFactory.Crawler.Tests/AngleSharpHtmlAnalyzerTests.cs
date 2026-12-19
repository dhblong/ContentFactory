using ContentFactory.Crawler.Infrastructure;

namespace ContentFactory.Crawler.Tests;

public sealed class AngleSharpHtmlAnalyzerTests
{
    private static readonly Uri Page = new("https://a.com/blog/post");

    private readonly AngleSharpHtmlAnalyzer _analyzer = new();

    [Fact]
    public void Reads_title_meta_headings_canonical_and_noindex()
    {
        const string html = """
            <html><head>
              <title>  Đèn ngủ gỗ  </title>
              <META NAME="Description" content="Mô tả ngắn">
              <link rel="canonical" href="/blog/post-goc">
              <meta name="robots" content="NOINDEX, follow">
            </head><body>
              <h2>B</h2><h1>A</h1><h3>C</h3><h4>bỏ</h4>
            </body></html>
            """;

        var page = _analyzer.Analyze(Page, html);

        Assert.Equal("Đèn ngủ gỗ", page.Title);
        Assert.Equal("Mô tả ngắn", page.MetaDescription);
        Assert.Equal([new(2, "B"), new(1, "A"), new(3, "C")], page.Headings);
        Assert.Equal("https://a.com/blog/post-goc", page.Canonical);
        Assert.True(page.MetaNoindex);
    }

    [Fact]
    public void Resolves_links_against_base_href()
    {
        const string html = """<html><head><base href="https://a.com/x/"></head><body><a href="y">1</a><a href="/z#k">2</a></body></html>""";

        var page = _analyzer.Analyze(Page, html);

        Assert.Equal(["https://a.com/x/y", "https://a.com/z"], page.Links.Select(l => l.AbsoluteUri));
    }

    [Fact]
    public void Links_are_absolute_distinct_and_skip_non_page_schemes()
    {
        const string html = """
            <body><a href="../a">1</a><a href="/a">2</a><a href="mailto:x@y.z">3</a><a href="#top">4</a>
            <a href="javascript:void(0)">5</a><a>6</a><a href="https://b.com/q" rel="nofollow">7</a></body>
            """;

        var page = _analyzer.Analyze(Page, html);

        Assert.Equal(["https://a.com/a", "https://b.com/q"], page.Links.Select(l => l.AbsoluteUri));
    }

    [Fact]
    public void Counts_words_without_script_and_style()
    {
        const string html = "<body><p>Đèn ngủ gỗ</p><script>var a = 1</script><style>p{}</style><noscript>bật js</noscript></body>";

        Assert.Equal(3, _analyzer.Analyze(Page, html).WordCount);
    }

    [Fact]
    public void Missing_elements_give_nulls_and_empty_lists()
    {
        var page = _analyzer.Analyze(Page, "<html><body></body></html>");

        Assert.Null(page.Title);
        Assert.Null(page.MetaDescription);
        Assert.Null(page.Canonical);
        Assert.False(page.MetaNoindex);
        Assert.Empty(page.Headings);
        Assert.Empty(page.Links);
        Assert.Equal(0, page.WordCount);
    }

    [Fact]
    public void Blank_title_counts_as_missing()
    {
        Assert.Null(_analyzer.Analyze(Page, "<title>   </title>").Title);
    }
}
