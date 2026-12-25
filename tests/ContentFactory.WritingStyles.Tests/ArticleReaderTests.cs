using System.IO.Compression;
using System.Text;
using ContentFactory.Markup;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Domain;
using ContentFactory.WritingStyles.Infrastructure;

namespace ContentFactory.WritingStyles.Tests;

public sealed class ArticleReaderTests : IDisposable
{
    private static readonly string Long = string.Concat(Enumerable.Repeat("<p>Đèn ngủ giúp phòng ấm cúng hơn.</p>", 20));
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly string _folder = Directory.CreateTempSubdirectory("cf-styles-").FullName;
    private readonly ArticleReader _reader = new(new MarkupConverter());

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string Save(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static ArticlePage Page(string html) => new(new Uri("https://f20.vn/bai"), html);

    [Fact]
    public void Page_keeps_the_article_and_drops_everything_around_it()
    {
        var result = _reader.ReadPage(Page($"""
            <html><head><title>Đèn | F20</title><meta property="og:title" content="Cách chọn đèn ngủ"></head><body>
            <nav>Trang chủ</nav><article><p>Tin khác ngắn</p></article>
            <article><header><h1>Tiêu đề</h1></header><h2>Vì sao cần đèn?</h2>{Long}<p>Xem <a href="/x">bộ sưu tập</a> nhé.</p><img src="a.jpg" alt="ảnh"><script>alert(1)</script><div class="related-posts">Bài liên quan</div></article>
            <footer>Hotline 0900</footer></body></html>
            """));

        var sample = result.Value;
        Assert.Equal(("Cách chọn đèn ngủ", "https://f20.vn/bai"), (sample.Title, sample.Source));
        Assert.StartsWith("## Vì sao cần đèn?", sample.Content);
        Assert.EndsWith("Xem bộ sưu tập nhé.", sample.Content);
        foreach (var noise in new[] { "Trang chủ", "Hotline", "alert", "liên quan", "a.jpg", "Tin khác" })
        {
            Assert.DoesNotContain(noise, sample.Content);
        }
    }

    [Fact]
    public void Page_without_article_markup_uses_the_block_with_most_paragraphs()
    {
        var sample = _reader.ReadPage(Page($"<h1>Đèn</h1><div><p>Giỏ hàng trống</p></div><div class='x'>{Long}</div>")).Value;

        Assert.Equal("Đèn", sample.Title);
        Assert.DoesNotContain("Giỏ hàng", sample.Content);
        Assert.Contains("ấm cúng", sample.Content);
    }

    [Fact]
    public void Page_built_by_javascript_asks_to_paste_instead() =>
        Assert.Equal(WritingStyleErrors.ArticleNotFound, _reader.ReadPage(Page("<div id='app'>Đang tải…</div>")).Error);

    [Fact]
    public async Task Text_markdown_and_html_files_are_read()
    {
        var bom = new byte[] { 0xEF, 0xBB, 0xBF };
        var text = (await _reader.ReadFileAsync(Save("bai mau.txt", [.. bom, .. Encoding.UTF8.GetBytes("Đèn đẹp")]), _ct)).Value;
        var markdown = (await _reader.ReadFileAsync(Save("b.MD", Encoding.UTF8.GetBytes("# Chọn đèn\r\n\r\nNội dung")), _ct)).Value;
        var html = (await _reader.ReadFileAsync(Save("c.html", Encoding.UTF8.GetBytes("<p>Ngắn <b>thôi</b></p>")), _ct)).Value;

        Assert.Equal(new SampleInput("bai mau", "Đèn đẹp", "bai mau.txt"), text);
        Assert.Equal("Chọn đèn", markdown.Title);
        Assert.Equal(("c", "Ngắn **thôi**"), (html.Title, html.Content));
    }

    [Fact]
    public async Task Bad_files_give_a_clear_reason()
    {
        Assert.Equal(WritingStyleErrors.FileUnsupported, (await _reader.ReadFileAsync(Save("a.pdf", [1]), _ct)).Error);
        Assert.Equal(WritingStyleErrors.FileNotUtf8, (await _reader.ReadFileAsync(Save("a.txt", [0xC4, 0x20, 0xFF]), _ct)).Error);
        Assert.Equal(WritingStyleErrors.ContentRequired, (await _reader.ReadFileAsync(Save("b.txt", [0x20, 0x0A]), _ct)).Error);
        Assert.Equal(WritingStyleErrors.FileCorrupt, (await _reader.ReadFileAsync(Save("a.docx", [1, 2, 3]), _ct)).Error);
        Assert.Equal("WritingStyle.FileUnreadable", (await _reader.ReadFileAsync(Path.Combine(_folder, "không có.txt"), _ct)).Error.Code);
    }

    [Fact]
    public async Task Word_files_keep_headings_lists_and_line_breaks()
    {
        const string Ns = "xmlns:w='http://schemas.openxmlformats.org/wordprocessingml/2006/main' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006'";
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "word/styles.xml", $"<w:styles {Ns}><w:style w:styleId='u2'><w:name w:val='heading 2'/></w:style></w:styles>");
            Write(zip, "word/document.xml", $"""
                <w:document {Ns}><w:body>
                <w:p><w:pPr><w:pStyle w:val='u2'/></w:pPr><w:r><w:t>Chọn </w:t></w:r><w:r><w:t>đèn</w:t></w:r></w:p>
                <w:p/>
                <w:p><w:r><w:t>Dòng một</w:t><w:br/><w:t>dòng hai</w:t></w:r></w:p>
                <w:p><w:pPr><w:numPr/></w:pPr><w:r><w:t>Ý đầu</w:t></w:r></w:p>
                <w:p><w:r><mc:AlternateContent><mc:Choice><w:p><w:r><w:t>Hộp chữ</w:t></w:r></w:p></mc:Choice><mc:Fallback><w:p><w:r><w:t>Hộp chữ</w:t></w:r></w:p></mc:Fallback></mc:AlternateContent></w:r></w:p>
                </w:body></w:document>
                """);
        }

        var sample = (await _reader.ReadFileAsync(Save("Bài Word.docx", buffer.ToArray()), _ct)).Value;

        Assert.Equal("Bài Word", sample.Title);
        Assert.Equal("## Chọn đèn\n\nDòng một\ndòng hai\n\n- Ý đầu\n\nHộp chữ", sample.Content);
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }
}
