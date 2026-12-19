using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using ContentFactory.Crawler.Application;

namespace ContentFactory.Crawler.Infrastructure;

/// <summary>Fetches one URL without following redirects; reads at most <see cref="MaxBodyBytes"/> of HTML or plain text.</summary>
public sealed partial class HttpPageFetcher(IHttpClientFactory httpClientFactory, TimeSpan? timeout = null) : IPageFetcher
{
    private readonly TimeSpan _timeout = timeout ?? Timeout;

    public const string HttpClientName = "ContentFactory.Crawler";
    public const string UserAgent = "ContentFactoryBot/1.0";
    public const int MaxBodyBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    static HttpPageFetcher() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public async Task<FetchResult> FetchAsync(Uri url, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        var client = httpClientFactory.CreateClient(HttpClientName);

        // One deadline for headers and body: HttpClient.Timeout alone stops at the headers when streaming.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_timeout);
        var token = deadline.Token;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            string? body = null;
            if (mediaType is "text/html" or "text/plain")
            {
                body = Decode(await ReadLimitedAsync(response.Content, token), response.Content.Headers.ContentType?.CharSet);
            }

            var location = response.Headers.Location is { } l ? new Uri(url, l) : null;
            var noindex = response.Headers.TryGetValues("X-Robots-Tag", out var tags)
                && tags.Any(t => t.Contains("noindex", StringComparison.OrdinalIgnoreCase));
            return new FetchResult((int)response.StatusCode, response.Content.Headers.ContentType?.ToString(), location, body, noindex,
                (int)watch.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Failed($"Hết thời gian chờ ({_timeout.TotalSeconds:0} giây).", watch);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return Failed($"Không kết nối được: {ex.Message}", watch);
        }
    }

    private static FetchResult Failed(string error, Stopwatch watch) =>
        new(null, null, null, null, false, (int)watch.ElapsedMilliseconds, error);

    private static async Task<byte[]> ReadLimitedAsync(HttpContent content, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while (buffer.Length < MaxBodyBytes && (read = await stream.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, MaxBodyBytes - buffer.Length)), ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static string Decode(byte[] bytes, string? charset)
    {
        // Older sites often declare the charset only in the page: <meta charset> or http-equiv Content-Type.
        if (string.IsNullOrWhiteSpace(charset))
        {
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 2048));
            charset = MetaCharset().Match(head) is { Success: true } m ? m.Groups[1].Value : null;
        }

        Encoding encoding;
        try
        {
            encoding = string.IsNullOrWhiteSpace(charset) ? Encoding.UTF8 : Encoding.GetEncoding(charset.Trim('"'));
        }
        catch (ArgumentException)
        {
            encoding = Encoding.UTF8;
        }

        return encoding.GetString(bytes);
    }

    [GeneratedRegex(@"<meta[^>]+charset\s*=\s*[""']?([\w.:-]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MetaCharset();
}
