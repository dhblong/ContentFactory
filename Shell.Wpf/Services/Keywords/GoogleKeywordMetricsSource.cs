using ContentFactory.GoogleServices.Application;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;

namespace ContentFactory.Shell.Wpf.Services.Keywords;

/// <summary>Nối kho từ khóa với Keyword Planner của Google Ads.</summary>
public sealed class GoogleKeywordMetricsSource(IGoogleKeywordPlanner planner) : IKeywordMetricsSource
{
    private const int IdeasPageSize = 1000;

    public async Task<KeywordMetricsLookup> GetMetricsAsync(IReadOnlyList<string> keywords, CancellationToken ct)
    {
        var results = await Call(() => planner.GetHistoricalMetricsAsync(keywords, ct));
        var byKey = new Dictionary<string, KeywordMetrics>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            byKey[KeywordInput.Key(result.Text)] = Map(result.Metrics);
        }

        // Google gộp các biến thể gần giống vào một kết quả; biến thể nào tự có kết quả riêng thì không coi là đã gộp.
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            foreach (var variant in result.CloseVariants)
            {
                var key = KeywordInput.Key(variant);
                if (!byKey.ContainsKey(key))
                {
                    merged.TryAdd(key, result.Text);
                }
            }
        }

        return new KeywordMetricsLookup(byKey, merged);
    }

    public async Task<KeywordIdeaPage> GetIdeasAsync(KeywordIdeaSeed seed, string? pageToken, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(seed);
        var googleSeed = new GoogleIdeaSeed(
            seed.Kind switch { KeywordSeedKind.Url => "url", KeywordSeedKind.Site => "site", _ => "keywords" },
            seed.Keywords,
            seed.Url,
            seed.Site);
        var page = await Call(() => planner.GetIdeasAsync(googleSeed, pageToken, IdeasPageSize, ct));
        return new KeywordIdeaPage([.. page.Ideas.Select(i => new KeywordIdea(i.Text, Map(i.Metrics)))], page.NextPageToken);
    }

    private static KeywordMetrics Map(GoogleKeywordMetrics metrics) => new(
        metrics.AvgMonthlySearches,
        metrics.Competition switch
        {
            "LOW" => Competition.Low,
            "MEDIUM" => Competition.Medium,
            "HIGH" => Competition.High,
            _ => null,
        },
        metrics.CompetitionIndex,
        metrics.LowBidMicros,
        metrics.HighBidMicros);

    private static async Task<T> Call<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (GoogleApiException ex)
        {
            throw new KeywordSourceException(ex.Message, ex);
        }
    }
}
