using System.Text;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Crawler.Tests;

public sealed class CrawlResultsTests
{
    // Each page gets its own title unless the test sets one, so titles only repeat on purpose.
    private const string Auto = "\u0001";

    internal static CrawledPage Page(string path, int? status = 200, string? title = Auto, string? meta = "M", bool h1 = true,
        bool noindex = false, string? redirect = null, string contentType = "text/html", int responseMs = 10, params string[] links) =>
        new(new Uri("https://a.com" + path), 0, status, status is null ? "Không kết nối được: x" : null, responseMs, contentType, title == Auto ? "T " + path : title, meta,
            h1 ? [new Heading(1, "H " + path)] : [], null, noindex, 100, redirect is null ? null : new Uri("https://a.com" + redirect),
            [.. links.Select(l => new Uri("https://a.com" + l))]);

    private static CrawlResults Results(params CrawledPage[] pages)
    {
        var results = new CrawlResults();
        results.AddRange(pages);
        return results;
    }

    [Fact]
    public void Classifies_errors_redirects_and_content_issues()
    {
        var results = Results(
            Page("/404", status: 404),
            Page("/down", status: null),
            Page("/old", status: 301, redirect: "/new"),
            Page("/no-title", title: null),
            Page("/no-meta", meta: " "),
            Page("/no-h1", h1: false),
            Page("/hidden", noindex: true),
            Page("/ok"));

        PageIssue Of(string path) => results.IssuesOf(results.Find(new Uri("https://a.com" + path))!);

        Assert.Equal(PageIssue.Error, Of("/404"));
        Assert.Equal(PageIssue.Error, Of("/down"));
        Assert.Equal(PageIssue.Redirect, Of("/old"));
        Assert.Equal(PageIssue.MissingTitle, Of("/no-title"));
        Assert.Equal(PageIssue.MissingMeta, Of("/no-meta"));
        Assert.Equal(PageIssue.MissingH1, Of("/no-h1"));
        Assert.Equal(PageIssue.Noindex, Of("/hidden"));
        Assert.Equal(PageIssue.None, Of("/ok"));
    }

    [Fact]
    public void Duplicate_titles_ignore_case_and_surrounding_spaces()
    {
        var results = Results(Page("/a", title: " Đèn "), Page("/b", title: "đèn"), Page("/c", status: 404, title: "Đèn"), Page("/d", title: "Khác"));

        Assert.Equal(["/a", "/b"], results.Pages.Where(p => results.IssuesOf(p).HasFlag(PageIssue.DuplicateTitle)).Select(p => p.Url.AbsolutePath));
    }

    [Fact]
    public void Duplicates_are_found_across_batches()
    {
        var results = Results(Page("/a", title: "X"));
        results.AddRange([Page("/b", title: "x")]);

        Assert.True(results.IssuesOf(results.Pages[0]).HasFlag(PageIssue.DuplicateTitle));
    }

    [Fact]
    public void Content_issues_only_apply_to_html_200_pages()
    {
        var results = Results(Page("/404", status: 404, title: null, meta: null, h1: false), Page("/f.pdf", title: null, contentType: "application/pdf"));

        Assert.Equal(PageIssue.Error, results.IssuesOf(results.Pages[0]));
        Assert.Equal(PageIssue.None, results.IssuesOf(results.Pages[1]));
    }

    [Fact]
    public void Inlinks_are_distinct_sources_excluding_self()
    {
        var results = Results(Page("/", links: ["/a", "/a", "/"]), Page("/b", links: ["/a"]), Page("/a", links: ["/a"]));

        Assert.Equal(["https://a.com/", "https://a.com/b"], results.InlinksOf(new Uri("https://a.com/a")).Select(u => u.AbsoluteUri));
        Assert.Empty(results.InlinksOf(new Uri("https://a.com/")));
    }

    [Fact]
    public void Count_reports_pages_per_issue_and_clear_empties()
    {
        var results = Results(Page("/a", title: null), Page("/b", title: null, h1: false), Page("/c"));

        Assert.Equal(2, results.Count(PageIssue.MissingTitle));
        Assert.Equal(1, results.Count(PageIssue.MissingH1));

        results.Clear();

        Assert.Empty(results.Pages);
        Assert.Equal(0, results.Count(PageIssue.MissingTitle));
        Assert.Null(results.Find(new Uri("https://a.com/a")));
    }
}

public sealed class CrawlCsvTests
{
    [Fact]
    public async Task Extra_columns_are_appended()
    {
        var results = new CrawlResults();
        results.AddRange([CrawlResultsTests.Page("/a"), CrawlResultsTests.Page("/b")]);
        using var stream = new MemoryStream();

        await CrawlCsv.WriteAsync(stream, results.Pages, results, TestContext.Current.CancellationToken,
            [new CsvColumn("Điểm SEO", p => p.Url.AbsolutePath == "/a" ? "87" : null)]);

        var lines = Encoding.UTF8.GetString(stream.ToArray()[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.EndsWith(",Chuyển hướng tới,Điểm SEO", lines[0]);
        Assert.EndsWith(",87", lines[1]);
        Assert.EndsWith(",", lines[2]);
    }

    [Fact]
    public async Task Csv_has_bom_header_and_quotes_commas_and_quotes()
    {
        var results = new CrawlResults();
        results.AddRange([
            CrawlResultsTests.Page("/a", title: "Đèn \"gỗ\", đẹp", noindex: true, links: ["/b"]),
            CrawlResultsTests.Page("/b", status: null),
        ]);
        using var stream = new MemoryStream();

        await CrawlCsv.WriteAsync(stream, results.Pages, results, TestContext.Current.CancellationToken);

        var bytes = stream.ToArray();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var lines = Encoding.UTF8.GetString(bytes[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(
            "URL,Mã trạng thái,Thời gian phản hồi (ms),Loại nội dung,Độ sâu,Title,Độ dài title,Meta description,Độ dài meta,H1,Số H1,Số từ,Canonical,Noindex,Số link vào,Chuyển hướng tới",
            lines[0]);
        Assert.Equal("https://a.com/a,200,10,text/html,0,\"Đèn \"\"gỗ\"\", đẹp\",13,M,1,H /a,1,100,,Có,0,", lines[1]);
        Assert.StartsWith("https://a.com/b,Lỗi: Không kết nối được: x,", lines[2]);
        Assert.Contains(",Không,1,", lines[2]);
    }
}
