using ContentFactory.GoogleServices.Application;
using ContentFactory.Keywords.Application;

namespace ContentFactory.Shell.Wpf.Services.Keywords;

/// <summary>Nối kho từ khóa với Search Console. Số liệu Search Console trễ khoảng 2 ngày nên khoảng thời gian kết thúc ở hôm kia.</summary>
public sealed class GoogleSearchQuerySource(IGoogleSearchConsole console, TimeProvider time) : ISearchQuerySource
{
    public async Task<IReadOnlyList<string>> ListSitesAsync(CancellationToken ct)
    {
        try
        {
            return await console.ListSitesAsync(ct);
        }
        catch (GoogleApiException ex)
        {
            throw new KeywordSourceException(ex.Message, ex);
        }
    }

    public async Task<IReadOnlyList<SearchQueryRow>> GetQueriesAsync(string site, SearchPeriod period, CancellationToken ct)
    {
        var end = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-2);
        var start = end.AddDays(period switch
        {
            SearchPeriod.Months3 => -89,
            SearchPeriod.Months12 => -364,
            _ => -27,
        });
        try
        {
            var rows = await console.QueryAsync(site, start, end, ct);
            return [.. rows.Select(r => new SearchQueryRow(r.Query, r.Impressions, r.Clicks, r.Position))];
        }
        catch (GoogleApiException ex)
        {
            throw new KeywordSourceException(ex.Message, ex);
        }
    }
}
