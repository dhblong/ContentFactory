namespace ContentFactory.Crawler.Application;

public interface IHtmlAnalyzer
{
    PageAnalysis Analyze(Uri pageUrl, string html);
}
