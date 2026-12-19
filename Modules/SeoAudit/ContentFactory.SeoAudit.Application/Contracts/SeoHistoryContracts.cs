namespace ContentFactory.SeoAudit.Application;

/// <summary>What a set of audits belongs to; <see cref="Crawl"/> = one crawl run (the source id is the run id).</summary>
public static class SeoSources
{
    public const string Crawl = "crawl";
}

/// <summary>A stored audit of one page. <paramref name="UrlHash"/> is the caller's key for the page (SHA-256 hex, 64 characters).</summary>
public sealed record PageAudit(string Url, string UrlHash, SeoReport Report);

/// <summary>The score of a whole source: average and how many pages fall in each colour band.</summary>
public sealed record SeoSummary(int AvgScore, int Good, int Ok, int Bad, int RulesVersion)
{
    public static SeoSummary From(IReadOnlyCollection<(int Score, int RulesVersion)> scores) => new(
        scores.Count == 0 ? 0 : (int)Math.Round(scores.Average(s => s.Score), MidpointRounding.AwayFromZero),
        scores.Count(s => SeoReport.BandOf(s.Score) == SeoReportBand.Good),
        scores.Count(s => SeoReport.BandOf(s.Score) == SeoReportBand.Ok),
        scores.Count(s => SeoReport.BandOf(s.Score) == SeoReportBand.Bad),
        scores.Count == 0 ? 0 : scores.Max(s => s.RulesVersion));
}
