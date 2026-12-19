using System.Globalization;
using System.Text;

namespace ContentFactory.Crawler.Application;

/// <summary>A column added after the crawler's own, e.g. a score computed elsewhere.</summary>
public sealed record CsvColumn(string Header, Func<CrawledPage, string?> Value);

/// <summary>Writes crawl rows as CSV that Excel opens with Vietnamese intact (UTF-8 with BOM, RFC 4180 quoting).</summary>
public static class CrawlCsv
{
    private static readonly string[] Header =
    [
        "URL", "Mã trạng thái", "Thời gian phản hồi (ms)", "Loại nội dung", "Độ sâu", "Title", "Độ dài title",
        "Meta description", "Độ dài meta", "H1", "Số H1", "Số từ", "Canonical", "Noindex", "Số link vào", "Chuyển hướng tới",
    ];

    public static async Task WriteAsync(
        Stream stream, IEnumerable<CrawledPage> pages, CrawlResults results, CancellationToken ct, IReadOnlyList<CsvColumn>? extra = null)
    {
        extra ??= [];
        await using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true) { NewLine = "\r\n" };
        await writer.WriteLineAsync(Row([.. Header, .. extra.Select(c => c.Header)]));
        foreach (var page in pages)
        {
            ct.ThrowIfCancellationRequested();
            var h1 = page.Headings.Where(h => h.Level == 1).ToList();
            await writer.WriteLineAsync(Row(
            [
                page.Url.AbsoluteUri,
                StatusText(page),
                Number(page.ResponseMs),
                page.ContentType,
                Number(page.Depth),
                page.Title,
                Number(page.Title?.Length ?? 0),
                page.MetaDescription,
                Number(page.MetaDescription?.Length ?? 0),
                h1.FirstOrDefault()?.Text,
                Number(h1.Count),
                Number(page.WordCount),
                page.Canonical,
                page.Noindex ? "Có" : "Không",
                Number(results.InlinksOf(page.Url).Count),
                page.RedirectTo?.AbsoluteUri,
                .. extra.Select(c => c.Value(page)),
            ]));
        }
    }

    /// <summary>The status column as the table shows it: the code, or "Lỗi: …" when no response came.</summary>
    public static string StatusText(CrawledPage page) =>
        page.StatusCode is { } code ? Number(code) : $"Lỗi: {page.Error}";

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Row(IEnumerable<string?> cells) => string.Join(',', cells.Select(Quote));

    private static string Quote(string? cell) =>
        cell is null ? string.Empty
        : cell.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{cell.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
        : cell;
}
