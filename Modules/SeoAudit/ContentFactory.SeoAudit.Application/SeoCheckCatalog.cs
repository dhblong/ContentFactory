using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Application;

/// <summary>Turns a stored rule code and outcome into a displayable check (group and rule name in Vietnamese).</summary>
public static class SeoCheckCatalog
{
    public static SeoCheck Describe(string code, SeoCheckResult result, string detail) =>
        SeoRules.Find(code) is { } rule
            ? new SeoCheck(code, GroupName(rule.Group), rule.Name, result, detail)
            : new SeoCheck(code, "Khác", code, result, detail);

    private static string GroupName(RuleGroup group) => group switch
    {
        RuleGroup.Keyword => "Từ khóa",
        RuleGroup.Basic => "Cơ bản",
        _ => "Dễ đọc",
    };
}
