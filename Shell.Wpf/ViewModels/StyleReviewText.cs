using ContentFactory.ContentGeneration.Application;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Nối bộ quy tắc văn phong với phần chấm bài, và đổi kết quả chấm thành chữ.</summary>
internal static class StyleReviewText
{
    /// <returns>Null khi văn phong chưa có quy tắc nào để chấm.</returns>
    public static ReviewGuide? ToGuide(StyleGuide? guide)
    {
        if (guide is null)
        {
            return null;
        }

        KeyValuePair<StyleAspect, string>[] rules =
        [
            new(StyleAspect.Address, guide.Address),
            new(StyleAspect.Tone, guide.Tone),
            new(StyleAspect.Sentences, guide.Sentences),
            new(StyleAspect.Opening, guide.Opening),
            new(StyleAspect.Closing, guide.Closing),
            new(StyleAspect.Headings, guide.Headings),
            new(StyleAspect.PreferredWords, guide.PreferredWords),
            new(StyleAspect.AvoidWords, guide.AvoidWords),
        ];
        rules = [.. rules.Where(r => !string.IsNullOrWhiteSpace(r.Value))];
        return rules.Length == 0 ? null : new ReviewGuide(rules, guide.Examples);
    }

    public static string Short(ArticleScore score)
    {
        var wrong = score.Findings.Where(f => f.Verdict != StyleVerdict.Met).Select(f => $"{Name(f.Aspect)} {Name(f.Verdict)}").ToList();
        return $"{score.Points} điểm" + (wrong.Count == 0 ? "" : $" · {string.Join(", ", wrong)}");
    }

    public static string Details(ArticleScore score)
    {
        List<string> lines = [$"Văn phong {score.Points}/100, {score.AiName} chấm"];
        foreach (var finding in score.Findings.Where(f => f.Verdict != StyleVerdict.Met))
        {
            lines.Add($"• {Name(finding.Aspect)}: {Name(finding.Verdict)}");
            lines.AddRange(finding.Issues.Select(i => i.Quote is null ? $"    {i.Fix}" : $"    “{i.Quote}” → {i.Fix}"));
        }

        if (score.Claims.Count > 0)
        {
            lines.Add("Cần kiểm tra vì yêu cầu viết không cung cấp:");
            lines.AddRange(score.Claims.Select(c => $"    “{c}”"));
        }

        return string.Join('\n', lines);
    }

    private static string Name(StyleVerdict verdict) => verdict == StyleVerdict.Wrong ? "sai" : "lệch nhẹ";

    private static string Name(StyleAspect aspect) => aspect switch
    {
        StyleAspect.Address => "Xưng hô",
        StyleAspect.Tone => "Giọng điệu",
        StyleAspect.Sentences => "Câu và đoạn",
        StyleAspect.Opening => "Mở bài",
        StyleAspect.Closing => "Kết bài",
        StyleAspect.Headings => "Tiêu đề",
        StyleAspect.PreferredWords => "Từ hay dùng",
        _ => "Từ nên tránh",
    };
}
