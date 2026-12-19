using System.Net;
using System.Net.Http.Headers;
using System.Text;
using ContentFactory.Crawler.Application;
using ContentFactory.Crawler.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Crawler.Tests;

public sealed class HttpPageFetcherTests
{
    private static readonly Uri Url = new("https://a.com/p");

    private static Task<FetchResult> Fetch(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new HttpPageFetcher(new StubFactory(new StubHandler(respond))).FetchAsync(Url, TestContext.Current.CancellationToken);

    private static HttpResponseMessage Html(byte[] body, string mediaType = "text/html", string? charset = "utf-8")
    {
        var content = new ByteArrayContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue(mediaType) { CharSet = charset };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    [Fact]
    public async Task Returns_status_content_type_and_body()
    {
        var result = await Fetch(_ => Html("<title>Đèn</title>"u8.ToArray()));

        Assert.Equal(200, result.StatusCode);
        Assert.StartsWith("text/html", result.ContentType);
        Assert.Equal("<title>Đèn</title>", result.Body);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Does_not_follow_redirects_and_returns_location()
    {
        var result = await Fetch(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.MovedPermanently);
            response.Headers.Location = new Uri("/new", UriKind.Relative);
            return response;
        });

        Assert.Equal(301, result.StatusCode);
        Assert.Equal("https://a.com/new", result.Location?.AbsoluteUri);
        Assert.Null(result.Body);
    }

    [Fact]
    public async Task Decodes_html_with_header_charset()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding("windows-1258").GetBytes("<title>Đèn</title>");

        var result = await Fetch(_ => Html(bytes, charset: "windows-1258"));

        Assert.Contains("Đèn", result.Body);
    }

    [Fact]
    public async Task Unknown_charset_falls_back_to_utf8()
    {
        var result = await Fetch(_ => Html("<p>Đèn</p>"u8.ToArray(), charset: "khong-co"));

        Assert.Equal("<p>Đèn</p>", result.Body);
    }

    [Fact]
    public async Task Reads_at_most_five_megabytes()
    {
        var result = await Fetch(_ => Html(Enumerable.Repeat((byte)'a', 6 * 1024 * 1024).ToArray()));

        Assert.Equal(HttpPageFetcher.MaxBodyBytes, result.Body!.Length);
    }

    [Fact]
    public async Task Non_text_body_is_not_read()
    {
        var result = await Fetch(_ => Html([1, 2, 3], "application/pdf", null));

        Assert.Equal("application/pdf", result.ContentType);
        Assert.Null(result.Body);
    }

    [Fact]
    public async Task Plain_text_body_is_read_for_robots()
    {
        var result = await Fetch(_ => Html("User-agent: *"u8.ToArray(), "text/plain"));

        Assert.Equal("User-agent: *", result.Body);
    }

    [Fact]
    public async Task Header_noindex_is_reported()
    {
        var result = await Fetch(_ =>
        {
            var response = Html("<p/>"u8.ToArray());
            response.Headers.Add("X-Robots-Tag", "googlebot: NoIndex");
            return response;
        });

        Assert.True(result.HeaderNoindex);
    }

    [Fact]
    public async Task Connection_failure_becomes_error_text()
    {
        var result = await Fetch(_ => throw new HttpRequestException("No such host is known."));

        Assert.Null(result.StatusCode);
        Assert.Equal("Không kết nối được: No such host is known.", result.Error);
    }

    [Fact]
    public async Task Timeout_becomes_error_text()
    {
        var result = await Fetch(_ => throw new TaskCanceledException("timeout", new TimeoutException()));

        Assert.Equal("Hết thời gian chờ (20 giây).", result.Error);
    }

    [Fact]
    public async Task A_stalled_body_times_out()
    {
        var fetcher = new HttpPageFetcher(new StubFactory(new StubHandler(_ =>
        {
            var content = new StreamContent(new StallingStream());
            content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        })), TimeSpan.FromMilliseconds(200));

        var result = await fetcher.FetchAsync(Url, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(result.StatusCode);
        Assert.StartsWith("Hết thời gian chờ", result.Error);
    }

    [Fact]
    public async Task Charset_from_meta_tag_is_used_when_header_has_none()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding("windows-1258").GetBytes("<html><head><meta charset=\"windows-1258\"><title>Đèn</title>");

        var result = await Fetch(_ => Html(bytes, charset: null));

        Assert.Contains("<title>Đèn</title>", result.Body);
    }

    [Fact]
    public async Task Charset_from_http_equiv_meta_is_used()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = Encoding.GetEncoding("windows-1258").GetBytes("<meta http-equiv=\"Content-Type\" content=\"text/html; charset=windows-1258\"><p>Đèn</p>");

        var result = await Fetch(_ => Html(bytes, charset: null));

        Assert.Contains("<p>Đèn</p>", result.Body);
    }

    [Fact]
    public void Module_registers_crawler_services()
    {
        using var provider = new ServiceCollection().AddCrawlerModule().BuildServiceProvider();

        Assert.IsType<CrawlEngine>(provider.GetRequiredService<ICrawler>());
        Assert.IsType<HttpPageFetcher>(provider.GetRequiredService<IPageFetcher>());
    }

    private sealed class StallingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => 0; set => throw new NotSupportedException(); }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = respond(request);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }

    private sealed class StubFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
