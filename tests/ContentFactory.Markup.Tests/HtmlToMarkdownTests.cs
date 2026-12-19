namespace ContentFactory.Markup.Tests;

public sealed class HtmlToMarkdownTests
{
    private readonly IMarkupConverter _converter = new MarkupConverter();

    [Fact]
    public void Headings_emphasis_and_paragraphs()
    {
        var md = _converter.ToMarkdown("<h1>Đèn ngủ</h1><h2>Chất liệu</h2><p>Gỗ <strong>óc chó</strong>, ánh sáng <em>ấm</em>.</p>");

        Assert.Contains("# Đèn ngủ", md);
        Assert.Contains("## Chất liệu", md);
        Assert.Contains("Gỗ **óc chó**, ánh sáng *ấm*.", md);
    }

    [Fact]
    public void Lists_links_and_images()
    {
        var md = _converter.ToMarkdown(
            "<ul><li>Phòng ngủ</li><li>Phòng khách</li></ul><ol><li>Một</li><li>Hai</li></ol>" +
            "<p><a href=\"https://example.com/den\">Xem</a> <img src=\"images/den.jpg\" alt=\"Đèn\"></p>");

        Assert.Contains("- Phòng ngủ", md);
        Assert.Contains("1. Một", md);
        Assert.Contains("2. Hai", md);
        Assert.Contains("[Xem](https://example.com/den)", md);
        Assert.Contains("![Đèn](images/den.jpg)", md);
    }

    [Fact]
    public void Tables_and_code_blocks()
    {
        var md = _converter.ToMarkdown(
            "<table><thead><tr><th>Mẫu</th><th>Giá</th></tr></thead><tbody><tr><td>A</td><td>100</td></tr></tbody></table>" +
            "<pre><code class=\"language-csharp\">var a = 1 &lt; 2;</code></pre>");

        Assert.Contains("| Mẫu | Giá |", md);
        Assert.Contains("| A | 100 |", md);
        Assert.Contains("```csharp", md);
        Assert.Contains("var a = 1 < 2;", md);
    }

    [Fact]
    public void Unknown_wrappers_keep_their_text()
    {
        var md = _converter.ToMarkdown("<p><span style=\"color:red\">Giảm</span> <font>giá</font> <mark>sốc</mark></p>");

        Assert.Equal("Giảm giá sốc", md.Trim());
    }

    [Theory]
    [InlineData("<script>alert('x')</script>")]
    [InlineData("<style>p{color:red}</style>")]
    [InlineData("<iframe src=\"https://evil\">khung</iframe>")]
    [InlineData("<noscript>bật JS</noscript>")]
    [InlineData("<object data=\"x\">vật</object><embed src=\"y\">")]
    [InlineData("<!-- ghi chú -->")]
    public void Dangerous_tags_and_comments_are_dropped_with_their_content(string fragment)
    {
        var md = _converter.ToMarkdown($"<p>Trước</p>{fragment}<p>Sau</p>");

        Assert.Equal("Trước\n\nSau", md.Trim().ReplaceLineEndings("\n"));
    }

    [Fact]
    public void Unsafe_link_targets_are_not_carried_into_markdown()
    {
        var md = _converter.ToMarkdown("<p><a href=\"javascript:alert(1)\">bấm</a></p>");

        Assert.DoesNotContain("javascript", md, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bấm", md);
    }

    [Fact]
    public void Empty_gives_empty()
    {
        Assert.Equal(string.Empty, _converter.ToMarkdown(string.Empty));
    }

    [Fact]
    public void Article_survives_a_round_trip()
    {
        const string article = """
            # Cách chọn đèn ngủ

            Ánh sáng **ấm** giúp ngủ ngon hơn; giá từ 200.000đ & có *bảo hành*.

            ## Tiêu chí

            - Chất liệu gỗ
            - Độ sáng < 300 lumen
            - [Xem mẫu](https://example.com/den-ngu)

            | Mẫu | Giá |
            | --- | --- |
            | Gỗ óc chó | 450.000 |

            ```text
            if a < b && c
            ```
            """;

        var html = _converter.ToHtml(article);
        var again = _converter.ToHtml(_converter.ToMarkdown(html));

        Assert.Equal(Normalize(html), Normalize(again));
    }

    private static string Normalize(string html) => string.Concat(html.Where(c => !char.IsWhiteSpace(c)));
}
