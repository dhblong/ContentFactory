using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Crawler.Application;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Services;

/// <summary>Tải một trang bài viết bằng bộ tải của Crawler; bộ tải không tự đi theo chuyển hướng nên làm ở đây.</summary>
public sealed class CrawlerArticlePageSource(IPageFetcher fetcher) : IArticlePageSource
{
    private const int MaxRedirects = 5;

    public async Task<Result<ArticlePage>> LoadAsync(Uri url, CancellationToken ct)
    {
        for (var i = 0; i <= MaxRedirects; i++)
        {
            var page = await fetcher.FetchAsync(url, ct);
            if (page.Error is not null)
            {
                return Failed(page.Error);
            }

            if (page.StatusCode is >= 300 and < 400 && page.Location is { Scheme: "http" or "https" } next)
            {
                url = next;
                continue;
            }

            if (page.StatusCode is not (>= 200 and < 300))
            {
                return Failed($"Trang trả về lỗi {page.StatusCode}. Hãy mở trang, sao chép bài rồi dán vào.");
            }

            return page.Body is { } html
                ? Result.Success(new ArticlePage(url, html))
                : Failed("Link này không phải trang bài viết.");
        }

        return Failed("Trang chuyển hướng quá nhiều lần.");
    }

    private static Result<ArticlePage> Failed(string message) => Result.Failure<ArticlePage>(new Error("ArticlePage.Failed", message));
}
