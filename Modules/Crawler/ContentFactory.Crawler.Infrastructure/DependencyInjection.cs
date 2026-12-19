using System.Net;
using ContentFactory.Crawler.Application;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Crawler.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddCrawlerModule(this IServiceCollection services)
    {
        services.AddHttpClient(HttpPageFetcher.HttpClientName, client =>
            {
                client.Timeout = HttpPageFetcher.Timeout;
                client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpPageFetcher.UserAgent);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.All,
            });
        services.AddSingleton<IPageFetcher, HttpPageFetcher>();
        services.AddSingleton<IHtmlAnalyzer, AngleSharpHtmlAnalyzer>();
        services.AddSingleton<ICrawler, CrawlEngine>();
        services.AddSingleton(new MigrationScriptSource(typeof(DependencyInjection).Assembly));
        services.AddSingleton<ICrawlHistory, DapperCrawlHistory>();
        return services;
    }
}
