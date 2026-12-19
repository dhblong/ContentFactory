namespace ContentFactory.SeoAudit.Application;

public enum SeoCheckResult
{
    Pass,
    Warn,
    Fail,
    NotApplicable,
}

/// <summary>Score colour: ≥ 80 good (green), 50–79 ok (orange), below 50 bad (red).</summary>
public enum SeoReportBand
{
    Good,
    Ok,
    Bad,
}

/// <summary>One rule's outcome. <paramref name="Group"/> and <paramref name="Name"/> are display text (Vietnamese).</summary>
public sealed record SeoCheck(string Code, string Group, string Name, SeoCheckResult Result, string Detail);

/// <summary>
/// The SEO score of one page. <paramref name="KeywordIsGuess"/> marks a keyword taken from the H1 or title because none was set.
/// Scores are comparable only between reports with the same <paramref name="RulesVersion"/>.
/// </summary>
public sealed record SeoReport(string? Keyword, bool KeywordIsGuess, int Score, int RulesVersion, IReadOnlyList<SeoCheck> Checks)
{
    public const int KeywordMaxLength = 200;

    public SeoReportBand Band => BandOf(Score);

    public static SeoReportBand BandOf(int score) => score >= 80 ? SeoReportBand.Good : score >= 50 ? SeoReportBand.Ok : SeoReportBand.Bad;
}
