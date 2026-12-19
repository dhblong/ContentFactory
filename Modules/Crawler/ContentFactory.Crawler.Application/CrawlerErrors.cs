using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Crawler.Application;

public static class CrawlerErrors
{
    public static readonly Error StartBlocked = new("Crawler.StartBlocked", "URL bắt đầu bị robots.txt chặn.");

    public static Error OutOfRange(string field, int min, int max) =>
        new("Crawler.OutOfRange", $"{field} phải từ {min:N0} đến {max:N0}.");
}
