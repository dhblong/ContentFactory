using System.Globalization;
using System.Text.RegularExpressions;

namespace ContentFactory.SeoAudit.Domain;

public enum RuleResult
{
    Pass,
    Warn,
    Fail,
    NotApplicable,
}

public enum RuleGroup
{
    Keyword,
    Basic,
    Readability,
}

public sealed record SeoRule(string Code, RuleGroup Group, int Weight, string Name);

public sealed record RuleCheck(string Code, RuleResult Result, string Detail);

/// <summary>
/// The SEO checks (in the spirit of Rank Math / Yoast) and the 0–100 score. Change <see cref="Version"/> whenever a rule,
/// threshold or weight changes, so scores from different rule sets are never compared as if they were the same.
/// </summary>
public static partial class SeoRules
{
    public const int Version = 2;

    private const int IntroMinWords = 30;
    private const int LongParagraphWords = 150;
    private const int LongSentenceWords = 30;

    public static IReadOnlyList<SeoRule> All { get; } =
    [
        new("KW_IN_TITLE", RuleGroup.Keyword, 8, "Từ khóa trong title"),
        new("KW_TITLE_START", RuleGroup.Keyword, 3, "Từ khóa ở đầu title"),
        new("KW_IN_META", RuleGroup.Keyword, 5, "Từ khóa trong meta description"),
        new("KW_IN_URL", RuleGroup.Keyword, 5, "Từ khóa trong URL"),
        new("KW_IN_INTRO", RuleGroup.Keyword, 5, "Từ khóa ở phần mở đầu"),
        new("KW_IN_SUBHEADINGS", RuleGroup.Keyword, 4, "Từ khóa trong H2/H3"),
        new("KW_DENSITY", RuleGroup.Keyword, 5, "Mật độ từ khóa"),
        new("KW_IN_IMAGE_ALT", RuleGroup.Keyword, 2, "Từ khóa trong alt ảnh"),
        new("KW_LSI_COVERAGE", RuleGroup.Keyword, 4, "Phủ từ khóa LSI"),
        new("TITLE_LENGTH", RuleGroup.Basic, 5, "Độ dài title"),
        new("META_LENGTH", RuleGroup.Basic, 5, "Độ dài meta description"),
        new("SINGLE_H1", RuleGroup.Basic, 5, "Một thẻ H1"),
        new("CONTENT_LENGTH", RuleGroup.Basic, 6, "Độ dài nội dung"),
        new("IMAGES_ALT", RuleGroup.Basic, 4, "Ảnh có alt"),
        new("INTERNAL_LINKS", RuleGroup.Basic, 4, "Link nội bộ"),
        new("EXTERNAL_LINKS", RuleGroup.Basic, 2, "Link ra ngoài"),
        new("URL_LENGTH", RuleGroup.Basic, 2, "Độ dài URL"),
        new("CANONICAL", RuleGroup.Basic, 3, "Thẻ canonical"),
        new("INDEXABLE", RuleGroup.Basic, 8, "Cho phép index"),
        new("SHORT_PARAGRAPHS", RuleGroup.Readability, 3, "Đoạn văn ngắn"),
        new("SENTENCE_LENGTH", RuleGroup.Readability, 3, "Độ dài câu"),
    ];

    private static readonly Dictionary<string, SeoRule> ByCode = All.ToDictionary(r => r.Code, StringComparer.Ordinal);

    public static SeoRule? Find(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>
    /// Runs every rule, in <see cref="All"/> order. Without a keyword the keyword rules are not applicable; when the keyword
    /// was taken from the title, the two title rules are not applicable (they would pass by construction).
    /// <paramref name="lsi"/> is the keyword's LSI list from the keyword bank; pass it only for a keyword the user chose.
    /// </summary>
    public static IReadOnlyList<RuleCheck> Evaluate(PageFacts facts, string? keyword, bool keywordFromTitle, IReadOnlyList<string>? lsi = null)
    {
        var kw = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();
        var words = KeywordText.CountWords(facts.Content);
        return
        [
            KeywordRule("KW_IN_TITLE", kw, keywordFromTitle, k => InTitle(facts, k)),
            KeywordRule("KW_TITLE_START", kw, keywordFromTitle, k => TitleStart(facts, k)),
            KeywordRule("KW_IN_META", kw, false, k => Found("KW_IN_META", KeywordText.Contains(facts.MetaDescription, k), "meta description")),
            KeywordRule("KW_IN_URL", kw, false, k => Found("KW_IN_URL", Slug(facts.Url).Contains(KeywordText.Slug(k), StringComparison.Ordinal), "URL")),
            KeywordRule("KW_IN_INTRO", kw, false, k => Intro(facts, k, words)),
            KeywordRule("KW_IN_SUBHEADINGS", kw, false, k => Found("KW_IN_SUBHEADINGS", facts.SubHeadings.Any(h => KeywordText.Contains(h, k)), "H2/H3")),
            KeywordRule("KW_DENSITY", kw, false, k => Density(facts, k, words)),
            KeywordRule("KW_IN_IMAGE_ALT", kw, false, k => ImageAltKeyword(facts, k)),
            KeywordRule("KW_LSI_COVERAGE", kw, false, _ => LsiCoverage(facts, lsi)),
            TitleLength(facts),
            MetaLength(facts),
            SingleH1(facts),
            ContentLength(words),
            ImagesAlt(facts),
            InternalLinks(facts),
            facts.ExternalLinks >= 1
                ? new("EXTERNAL_LINKS", RuleResult.Pass, $"{facts.ExternalLinks} link ra website khác.")
                : new("EXTERNAL_LINKS", RuleResult.Warn, "Không có link ra website khác (nên dẫn ít nhất 1 nguồn uy tín)."),
            UrlLength(facts),
            string.IsNullOrWhiteSpace(facts.Canonical)
                ? new("CANONICAL", RuleResult.Warn, "Chưa có thẻ canonical.")
                : new("CANONICAL", RuleResult.Pass, $"Canonical: {facts.Canonical}"),
            facts.Noindex
                ? new("INDEXABLE", RuleResult.Fail, "Trang đặt noindex: Google sẽ không lập chỉ mục.")
                : new("INDEXABLE", RuleResult.Pass, "Trang cho phép lập chỉ mục."),
            Paragraphs(facts),
            Sentences(facts),
        ];
    }

    /// <summary>Σ(weight × factor) / Σ(weight of applicable rules) × 100; Pass 1, Warn 0.5, Fail 0.</summary>
    public static int Score(IReadOnlyList<RuleCheck> checks)
    {
        double earned = 0, total = 0;
        foreach (var check in checks)
        {
            if (check.Result == RuleResult.NotApplicable || Find(check.Code) is not { } rule)
            {
                continue;
            }

            total += rule.Weight;
            earned += rule.Weight * check.Result switch { RuleResult.Pass => 1, RuleResult.Warn => 0.5, _ => 0 };
        }

        return total == 0 ? 0 : (int)Math.Round(earned / total * 100, MidpointRounding.AwayFromZero);
    }

    private static RuleCheck KeywordRule(string code, string? keyword, bool skip, Func<string, RuleCheck> rule) =>
        keyword is null ? new(code, RuleResult.NotApplicable, "Chưa có từ khóa chính.")
        : skip ? new(code, RuleResult.NotApplicable, "Từ khóa tạm lấy từ title nên không chấm tiêu chí này.")
        : rule(keyword);

    private static RuleCheck Found(string code, bool found, string where) =>
        found ? new(code, RuleResult.Pass, $"Có từ khóa trong {where}.") : new(code, RuleResult.Fail, $"Không có từ khóa trong {where}.");

    /// <summary>Pass from 50% of the LSI found in the content, Warn from 25%, else Fail; lists up to five missing.</summary>
    private static RuleCheck LsiCoverage(PageFacts facts, IReadOnlyList<string>? lsi)
    {
        var terms = (lsi ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        if (terms.Count == 0)
        {
            return new("KW_LSI_COVERAGE", RuleResult.NotApplicable, "Từ khóa chưa có LSI trong kho.");
        }

        var missing = terms.Where(t => !KeywordText.Contains(facts.Content, t)).ToList();
        var found = terms.Count - missing.Count;
        var detail = $"{found}/{terms.Count} LSI";
        if (missing.Count > 0)
        {
            detail += ": thiếu " + string.Join(", ", missing.Take(5)) + (missing.Count > 5 ? "…" : "");
        }

        var result = found * 2 >= terms.Count ? RuleResult.Pass
            : found * 4 >= terms.Count ? RuleResult.Warn
            : RuleResult.Fail;
        return new("KW_LSI_COVERAGE", result, detail);
    }

    private static RuleCheck InTitle(PageFacts facts, string keyword) => Found("KW_IN_TITLE", KeywordText.Contains(facts.Title, keyword), "title");

    private static RuleCheck TitleStart(PageFacts facts, string keyword)
    {
        var index = KeywordText.IndexOf(facts.Title, keyword);
        var length = KeywordText.Normalize(facts.Title).Length;
        return index < 0 ? new("KW_TITLE_START", RuleResult.Fail, "Title không chứa từ khóa.")
            : index * 2 < length ? new("KW_TITLE_START", RuleResult.Pass, "Từ khóa nằm ở nửa đầu title.")
            : new("KW_TITLE_START", RuleResult.Fail, "Từ khóa nằm ở nửa sau title; nên đưa lên đầu.");
    }

    private static RuleCheck Intro(PageFacts facts, string keyword, int words)
    {
        var take = Math.Max((int)Math.Ceiling(words * 0.1), IntroMinWords);
        var intro = string.Join(' ', facts.Content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(take));
        return KeywordText.Contains(intro, keyword)
            ? new("KW_IN_INTRO", RuleResult.Pass, "Từ khóa xuất hiện ở phần mở đầu.")
            : new("KW_IN_INTRO", RuleResult.Fail, $"Không có từ khóa trong {take} từ đầu tiên của nội dung.");
    }

    private static RuleCheck Density(PageFacts facts, string keyword, int words)
    {
        var count = KeywordText.CountOccurrences(facts.Content, keyword);
        var density = words == 0 ? 0 : count * 100.0 / words;
        var detail = string.Create(CultureInfo.GetCultureInfo("vi-VN"), $"Mật độ {density:0.0}% ({count} lần / {words} từ); nên 0,5–2,5%.");
        var result = density is >= 0.5 and <= 2.5 ? RuleResult.Pass
            : density is >= 0.3 and <= 3.5 ? RuleResult.Warn
            : RuleResult.Fail;
        return new("KW_DENSITY", result, detail);
    }

    private static RuleCheck ImageAltKeyword(PageFacts facts, string keyword) =>
        facts.ImageAlts.Count == 0 ? new("KW_IN_IMAGE_ALT", RuleResult.NotApplicable, "Trang không có ảnh.")
        : Found("KW_IN_IMAGE_ALT", facts.ImageAlts.Any(a => KeywordText.Contains(a, keyword)), "alt của ảnh");

    private static RuleCheck TitleLength(PageFacts facts)
    {
        var length = Length(facts.Title);
        return length switch
        {
            0 => new("TITLE_LENGTH", RuleResult.Fail, "Thiếu title."),
            >= 30 and <= 60 => new("TITLE_LENGTH", RuleResult.Pass, $"Title dài {length} ký tự."),
            <= 70 => new("TITLE_LENGTH", RuleResult.Warn, $"Title dài {length} ký tự; nên 30–60."),
            _ => new("TITLE_LENGTH", RuleResult.Fail, $"Title dài {length} ký tự, quá 70; Google sẽ cắt bớt."),
        };
    }

    private static RuleCheck MetaLength(PageFacts facts)
    {
        var length = Length(facts.MetaDescription);
        return length switch
        {
            0 => new("META_LENGTH", RuleResult.Fail, "Thiếu meta description."),
            >= 120 and <= 160 => new("META_LENGTH", RuleResult.Pass, $"Meta description dài {length} ký tự."),
            (>= 50 and < 120) or (> 160 and <= 180) => new("META_LENGTH", RuleResult.Warn, $"Meta description dài {length} ký tự; nên 120–160."),
            _ => new("META_LENGTH", RuleResult.Fail, $"Meta description dài {length} ký tự; nên 120–160."),
        };
    }

    private static RuleCheck SingleH1(PageFacts facts) => facts.H1s.Count switch
    {
        0 => new("SINGLE_H1", RuleResult.Fail, "Không có thẻ H1."),
        1 => new("SINGLE_H1", RuleResult.Pass, "Có đúng 1 thẻ H1."),
        var n => new("SINGLE_H1", RuleResult.Warn, $"Có {n} thẻ H1; nên chỉ 1."),
    };

    private static RuleCheck ContentLength(int words) => words switch
    {
        >= 600 => new("CONTENT_LENGTH", RuleResult.Pass, $"Nội dung {words} từ."),
        >= 300 => new("CONTENT_LENGTH", RuleResult.Warn, $"Nội dung {words} từ; nên từ 600 từ."),
        _ => new("CONTENT_LENGTH", RuleResult.Fail, $"Nội dung chỉ {words} từ; nên từ 600 từ."),
    };

    private static RuleCheck ImagesAlt(PageFacts facts)
    {
        if (facts.ImageAlts.Count == 0)
        {
            return new("IMAGES_ALT", RuleResult.NotApplicable, "Trang không có ảnh.");
        }

        var missing = facts.ImageAlts.Count(string.IsNullOrWhiteSpace);
        var detail = $"{missing}/{facts.ImageAlts.Count} ảnh thiếu alt.";
        return missing == 0 ? new("IMAGES_ALT", RuleResult.Pass, $"Cả {facts.ImageAlts.Count} ảnh đều có alt.")
            : missing * 5 <= facts.ImageAlts.Count ? new("IMAGES_ALT", RuleResult.Warn, detail)
            : new("IMAGES_ALT", RuleResult.Fail, detail);
    }

    private static RuleCheck InternalLinks(PageFacts facts) => facts.InternalLinks switch
    {
        >= 3 => new("INTERNAL_LINKS", RuleResult.Pass, $"{facts.InternalLinks} link nội bộ."),
        >= 1 => new("INTERNAL_LINKS", RuleResult.Warn, $"Chỉ {facts.InternalLinks} link nội bộ; nên từ 3."),
        _ => new("INTERNAL_LINKS", RuleResult.Fail, "Không có link nội bộ."),
    };

    private static RuleCheck UrlLength(PageFacts facts)
    {
        var length = facts.Url.AbsoluteUri.Length;
        return length switch
        {
            <= 75 => new("URL_LENGTH", RuleResult.Pass, $"URL dài {length} ký tự."),
            <= 115 => new("URL_LENGTH", RuleResult.Warn, $"URL dài {length} ký tự; nên tối đa 75."),
            _ => new("URL_LENGTH", RuleResult.Fail, $"URL dài {length} ký tự; quá dài."),
        };
    }

    private static RuleCheck Paragraphs(PageFacts facts)
    {
        if (facts.ParagraphWords.Count == 0)
        {
            return new("SHORT_PARAGRAPHS", RuleResult.NotApplicable, "Trang không có đoạn văn <p>.");
        }

        var tooLong = facts.ParagraphWords.Count(w => w > LongParagraphWords);
        return tooLong switch
        {
            0 => new("SHORT_PARAGRAPHS", RuleResult.Pass, $"Không đoạn nào quá {LongParagraphWords} từ."),
            <= 2 => new("SHORT_PARAGRAPHS", RuleResult.Warn, $"{tooLong} đoạn dài quá {LongParagraphWords} từ."),
            _ => new("SHORT_PARAGRAPHS", RuleResult.Fail, $"{tooLong} đoạn dài quá {LongParagraphWords} từ; nên chia nhỏ."),
        };
    }

    private static RuleCheck Sentences(PageFacts facts)
    {
        var sentences = SentenceBreak().Split(facts.Content).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (sentences.Count == 0)
        {
            return new("SENTENCE_LENGTH", RuleResult.NotApplicable, "Trang không có nội dung chữ.");
        }

        var longCount = sentences.Count(s => KeywordText.CountWords(s) > LongSentenceWords);
        var percent = longCount * 100.0 / sentences.Count;
        var detail = $"{longCount}/{sentences.Count} câu dài quá {LongSentenceWords} từ ({percent:0}%).";
        var result = percent <= 25 ? RuleResult.Pass : percent <= 40 ? RuleResult.Warn : RuleResult.Fail;
        return new("SENTENCE_LENGTH", result, detail);
    }

    private static int Length(string? text) => KeywordText.Normalize(text).Length;

    private static string Slug(Uri url) => KeywordText.Slug(Uri.UnescapeDataString(url.AbsolutePath));

    [GeneratedRegex(@"(?<=[.!?…])\s+")]
    private static partial Regex SentenceBreak();
}
