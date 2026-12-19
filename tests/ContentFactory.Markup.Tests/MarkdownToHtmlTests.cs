using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Markup.Tests;

public sealed class MarkdownToHtmlTests
{
    private readonly IMarkupConverter _converter = new MarkupConverter();

    [Fact]
    public void Headings_paragraphs_and_emphasis()
    {
        var html = _converter.ToHtml("# Đèn ngủ\n\nĐèn **gỗ** óc chó, ánh sáng *ấm*.");

        Assert.Contains("<h1", html);
        Assert.Contains("Đèn ngủ</h1>", html);
        Assert.Contains("<p>Đèn <strong>gỗ</strong> óc chó, ánh sáng <em>ấm</em>.</p>", html);
    }

    [Fact]
    public void Nested_lists()
    {
        var html = _converter.ToHtml("- Phòng ngủ\n  1. Đèn ngủ\n  2. Đèn tường\n- Phòng khách");

        Assert.Contains("<ul>", html);
        Assert.Contains("<ol>", html);
        Assert.Contains("<li>Đèn tường</li>", html);
    }

    [Fact]
    public void Pipe_tables_strikethrough_task_lists_and_autolinks()
    {
        var html = _converter.ToHtml("| Mẫu | Giá |\n|---|---|\n| A | 100 |\n\n~~cũ~~\n\n- [x] xong\n\nhttps://example.com");

        Assert.Contains("<table>", html);
        Assert.Contains("<td>100</td>", html);
        Assert.Contains("<del>cũ</del>", html);
        Assert.Contains("type=\"checkbox\"", html);
        Assert.Contains("<a href=\"https://example.com\">", html);
    }

    [Fact]
    public void Fenced_code_is_escaped()
    {
        var html = _converter.ToHtml("```html\n<b>a & b</b>\n```");

        Assert.Contains("<pre><code class=\"language-html\">&lt;b&gt;a &amp; b&lt;/b&gt;", html);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("chữ <img src=x onerror=alert(1)> chữ")]
    [InlineData("<iframe src=\"https://evil\"></iframe>")]
    public void Raw_html_is_escaped_not_rendered(string markdown)
    {
        var html = _converter.ToHtml(markdown);

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<iframe", html);
        Assert.Contains("&lt;", html);
    }

    [Theory]
    [InlineData("[bấm](javascript:alert(1))")]
    [InlineData("[bấm](JaVaScRiPt:alert(1))")]
    [InlineData("[bấm](vbscript:x)")]
    [InlineData("![ảnh](data:image/svg+xml;base64,AAAA)")]
    [InlineData("<javascript:alert(1)>")]
    public void Unsafe_link_and_image_schemes_become_hash(string markdown)
    {
        var html = _converter.ToHtml(markdown);

        Assert.DoesNotContain("script:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("[a](https://example.com/x?y=1)", "href=\"https://example.com/x?y=1\"")]
    [InlineData("[a](http://example.com)", "href=\"http://example.com\"")]
    [InlineData("[a](mailto:shop@example.com)", "href=\"mailto:shop@example.com\"")]
    [InlineData("[a](/danh-muc/den-ngu)", "href=\"/danh-muc/den-ngu\"")]
    [InlineData("[a](#muc-2)", "href=\"#muc-2\"")]
    [InlineData("![ảnh](images/den.jpg)", "src=\"images/den.jpg\"")]
    public void Safe_links_are_kept(string markdown, string expected)
    {
        Assert.Contains(expected, _converter.ToHtml(markdown));
    }

    [Fact]
    public void Empty_gives_empty_and_null_throws()
    {
        Assert.Equal(string.Empty, _converter.ToHtml(string.Empty));
        Assert.Throws<ArgumentNullException>(() => _converter.ToHtml(null!));
        Assert.Throws<ArgumentNullException>(() => _converter.ToMarkdown(null!));
    }

    [Fact]
    public void AddMarkup_registers_one_shared_converter()
    {
        using var provider = new ServiceCollection().AddMarkup().BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<IMarkupConverter>(), provider.GetRequiredService<IMarkupConverter>());
    }
}
