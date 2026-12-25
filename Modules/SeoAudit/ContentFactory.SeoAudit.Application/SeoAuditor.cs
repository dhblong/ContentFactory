using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Application;

public sealed class SeoAuditor(IHtmlFactsReader reader) : ISeoAuditor
{
    public SeoReport Audit(Uri url, string html, string? keyword, IReadOnlyList<string>? lsi = null)
    {
        var facts = reader.Read(url, html);
        var (chosen, isGuess, fromTitle) = ChooseKeyword(facts, keyword);
        var checks = SeoRules.Evaluate(facts, chosen, fromTitle, isGuess ? null : lsi);
        return new SeoReport(chosen, isGuess, SeoRules.Score(checks), SeoRules.Version, [.. checks.Select(ToContract)]);
    }

    private static (string? Keyword, bool IsGuess, bool FromTitle) ChooseKeyword(PageFacts facts, string? keyword)
    {
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            return (Cut(keyword), false, false);
        }

        if (facts.H1s.FirstOrDefault(h => !string.IsNullOrWhiteSpace(h)) is { } h1)
        {
            return (Cut(h1), true, false);
        }

        return string.IsNullOrWhiteSpace(facts.Title) ? (null, false, false) : (Cut(facts.Title), true, true);
    }

    private static string Cut(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length <= SeoReport.KeywordMaxLength ? trimmed : trimmed[..SeoReport.KeywordMaxLength];
    }

    private static SeoCheck ToContract(RuleCheck check) => SeoCheckCatalog.Describe(check.Code, (SeoCheckResult)check.Result, check.Detail);
}
