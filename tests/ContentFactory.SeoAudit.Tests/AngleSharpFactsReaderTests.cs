using ContentFactory.SeoAudit.Infrastructure;

namespace ContentFactory.SeoAudit.Tests;

public sealed class AngleSharpFactsReaderTests
{
    private static readonly Uri Url = new("https://www.a.com/blog/den-ngu");

    private const string Html =
        """
        <html><head>
          <title>  Đèn ngủ gỗ  </title>
          <meta name="Description" content="Mô tả đèn ngủ">
          <meta name="robots" content="index, NOINDEX">
          <link rel="canonical" href="https://a.com/blog/den-ngu">
        </head><body>
          <header><a href="/">Trang chủ</a><img src="logo.png"></header>
          <nav><a href="/menu">Menu</a></nav>
          <main>
            <h1>Đèn ngủ gỗ</h1>
            <h2>Cách chọn</h2><h3>Giá</h3><h4>Bỏ qua</h4>
            <p>Đoạn một có năm chữ.</p>
            <p>Đoạn <b>hai</b> có bốn.</p>
            <script>var x = "không đếm";</script>
            <img src="a.jpg" alt="đèn ngủ"><img src="b.jpg"><img src="c.jpg" alt="  ">
            <a href="/san-pham">sp</a><a href="https://a.com/x">x</a><a href="//www.a.com/y">y</a>
            <a href="https://other.vn/">o</a><a href="mailto:a@a.com">m</a><a href="#top">t</a>
          </main>
          <footer><a href="https://facebook.com/a">fb</a></footer>
        </body></html>
        """;

    private static readonly ContentFactory.SeoAudit.Domain.PageFacts Facts = new AngleSharpFactsReader().Read(Url, Html);

    [Fact]
    public void Reads_head_tags()
    {
        Assert.Equal("Đèn ngủ gỗ", Facts.Title);
        Assert.Equal("Mô tả đèn ngủ", Facts.MetaDescription);
        Assert.Equal("https://a.com/blog/den-ngu", Facts.Canonical);
        Assert.True(Facts.Noindex);
        Assert.Equal(Url, Facts.Url);
    }

    [Fact]
    public void Reads_headings()
    {
        Assert.Equal(["Đèn ngủ gỗ"], Facts.H1s);
        Assert.Equal(["Cách chọn", "Giá"], Facts.SubHeadings);
    }

    [Fact]
    public void Content_is_the_main_text_without_menus_or_scripts()
    {
        Assert.Contains("Đoạn một có năm chữ.", Facts.Content);
        Assert.Contains("Đoạn hai có bốn.", Facts.Content);
        Assert.DoesNotContain("Menu", Facts.Content);
        Assert.DoesNotContain("không đếm", Facts.Content);
        Assert.DoesNotContain("Trang chủ", Facts.Content);
        Assert.Equal([5, 4], Facts.ParagraphWords);
    }

    [Fact]
    public void Images_and_links_are_counted_in_the_main_content_only()
    {
        Assert.Equal(["đèn ngủ", null, "  "], Facts.ImageAlts);
        Assert.Equal(3, Facts.InternalLinks);
        Assert.Equal(1, Facts.ExternalLinks);
    }

    [Fact]
    public void Falls_back_to_body_and_separates_block_text()
    {
        var facts = new AngleSharpFactsReader().Read(Url, "<body><div>một</div><div>hai</div><p>ba bốn</p></body>");

        Assert.Equal(4, ContentFactory.SeoAudit.Domain.KeywordText.CountWords(facts.Content));
        Assert.Null(facts.Title);
        Assert.Null(facts.Canonical);
        Assert.False(facts.Noindex);
    }

    [Fact]
    public void Base_href_is_honoured_for_links()
    {
        var facts = new AngleSharpFactsReader().Read(Url, "<head><base href=\"https://other.vn/\"></head><body><a href=\"x\">x</a></body>");

        Assert.Equal(0, facts.InternalLinks);
        Assert.Equal(1, facts.ExternalLinks);
    }
}
