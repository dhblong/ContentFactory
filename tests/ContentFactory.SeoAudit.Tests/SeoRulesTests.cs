using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Tests;

public sealed class SeoRulesTests
{
    private const string Keyword = "đèn ngủ";

    /// <summary>A page that passes every rule; each test changes one thing.</summary>
    internal static PageFacts Perfect(
        string? title = "Đèn ngủ gỗ đẹp cho phòng ngủ ấm cúng và hiện đại",
        string? meta = null,
        string url = "https://a.com/den-ngu",
        string[]? h1 = null,
        string[]? sub = null,
        string? content = null,
        int[]? paragraphs = null,
        string?[]? alts = null,
        int internalLinks = 5,
        int externalLinks = 1,
        string? canonical = "https://a.com/den-ngu",
        bool noindex = false) =>
        new(new Uri(url),
            title,
            meta ?? "Đèn ngủ gỗ thủ công, ánh sáng dịu, tiết kiệm điện. Chọn mẫu đèn ngủ hợp phòng ngủ của bạn với giá tốt và giao hàng nhanh.",
            h1 ?? ["Đèn ngủ gỗ"],
            sub ?? ["Cách chọn đèn ngủ"],
            content ?? Text(700, 7),
            paragraphs ?? [100, 100, 100, 100, 100, 100, 100],
            alts ?? ["đèn ngủ gỗ"],
            internalLinks,
            externalLinks,
            canonical,
            noindex);

    /// <summary><paramref name="words"/> words in 10-word sentences, the keyword (2 words) appearing <paramref name="keywordTimes"/> times, first at the start.</summary>
    internal static string Text(int words, int keywordTimes, int wordsPerSentence = 10)
    {
        var list = new List<string>();
        var gap = keywordTimes == 0 ? int.MaxValue : words / keywordTimes;
        while (list.Count < words)
        {
            if (keywordTimes > 0 && list.Count % gap == 0 && list.Count / gap < keywordTimes)
            {
                list.Add("đèn");
                list.Add("ngủ");
            }
            else
            {
                list.Add("chữ");
            }
        }

        return string.Join(' ', list.Take(words).Select((w, i) => (i + 1) % wordsPerSentence == 0 && w == "chữ" ? w + "." : w));
    }

    private static RuleCheck Check(PageFacts facts, string code, string? keyword = Keyword, bool fromTitle = false) =>
        Assert.Single(SeoRules.Evaluate(facts, keyword, fromTitle), c => c.Code == code);

    private static RuleResult Result(PageFacts facts, string code, string? keyword = Keyword, bool fromTitle = false) =>
        Check(facts, code, keyword, fromTitle).Result;

    [Fact]
    public void Perfect_page_passes_every_rule_and_scores_100()
    {
        var checks = SeoRules.Evaluate(Perfect(), Keyword, false);

        Assert.Equal(SeoRules.All.Select(r => r.Code), checks.Select(c => c.Code));
        Assert.All(checks.Where(c => c.Code != "KW_LSI_COVERAGE"), c => Assert.True(c.Result == RuleResult.Pass, $"{c.Code}: {c.Detail}"));
        Assert.Equal(RuleResult.NotApplicable, checks.Single(c => c.Code == "KW_LSI_COVERAGE").Result);
        Assert.Equal(100, SeoRules.Score(checks));
    }

    [Fact]
    public void Rule_set_matches_the_spec()
    {
        Assert.Equal(21, SeoRules.All.Count);
        Assert.Equal(9, SeoRules.All.Count(r => r.Group == RuleGroup.Keyword));
        Assert.Equal(10, SeoRules.All.Count(r => r.Group == RuleGroup.Basic));
        Assert.Equal(2, SeoRules.All.Count(r => r.Group == RuleGroup.Readability));
        Assert.Equal(91, SeoRules.All.Sum(r => r.Weight));
    }

    [Fact]
    public void Without_keyword_every_keyword_rule_is_not_applicable()
    {
        var checks = SeoRules.Evaluate(Perfect(), null, false);

        Assert.All(checks.Where(c => c.Code.StartsWith("KW_", StringComparison.Ordinal)), c => Assert.Equal(RuleResult.NotApplicable, c.Result));
        Assert.Equal(100, SeoRules.Score(checks));
    }

    [Fact]
    public void Keyword_guessed_from_title_skips_the_title_rules_only()
    {
        Assert.Equal(RuleResult.NotApplicable, Result(Perfect(), "KW_IN_TITLE", fromTitle: true));
        Assert.Equal(RuleResult.NotApplicable, Result(Perfect(), "KW_TITLE_START", fromTitle: true));
        Assert.Equal(RuleResult.Pass, Result(Perfect(), "KW_IN_META", fromTitle: true));
    }

    [Fact]
    public void Keyword_in_title_and_its_position()
    {
        Assert.Equal(RuleResult.Fail, Result(Perfect(title: "Phòng ngủ ấm cúng với nhiều mẫu đẹp hiện đại"), "KW_IN_TITLE"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(title: "Phòng ngủ ấm cúng với nhiều mẫu đẹp hiện đại"), "KW_TITLE_START"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(title: "Phòng ngủ ấm cúng hiện đại với đèn ngủ"), "KW_TITLE_START"));
        Assert.Equal(RuleResult.Pass, Result(Perfect(title: "Phòng ngủ đẹp với đèn ngủ gỗ thủ công cao cấp"), "KW_TITLE_START"));
    }

    [Fact]
    public void Keyword_in_meta_url_intro_subheadings_and_alt()
    {
        Assert.Equal(RuleResult.Fail, Result(Perfect(meta: "Mô tả không có cụm cần tìm, chỉ có chữ thường cho đủ độ dài của một thẻ meta description chuẩn mực. Thêm vài chữ."), "KW_IN_META"));
        Assert.Equal(RuleResult.Pass, Result(Perfect(url: "https://a.com/%C4%91%C3%A8n-ng%E1%BB%A7"), "KW_IN_URL"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(url: "https://a.com/san-pham/123"), "KW_IN_URL"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(sub: ["Cách chọn mẫu"]), "KW_IN_SUBHEADINGS"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(alts: ["ảnh gỗ"]), "KW_IN_IMAGE_ALT"));
        Assert.Equal(RuleResult.NotApplicable, Result(Perfect(alts: []), "KW_IN_IMAGE_ALT"));
    }

    [Fact]
    public void Intro_is_the_first_tenth_of_the_content_but_at_least_30_words()
    {
        var late = "chữ " + string.Join(' ', Enumerable.Repeat("chữ", 100)) + " đèn ngủ";
        Assert.Equal(RuleResult.Fail, Result(Perfect(content: late), "KW_IN_INTRO"));

        var within30 = string.Join(' ', Enumerable.Repeat("chữ", 25)) + " đèn ngủ " + string.Join(' ', Enumerable.Repeat("chữ", 40));
        Assert.Equal(RuleResult.Pass, Result(Perfect(content: within30), "KW_IN_INTRO"));
    }

    [Theory]
    [InlineData(4, RuleResult.Warn)]   // 4 / 1000 = 0.4 %
    [InlineData(5, RuleResult.Pass)]   // 0.5 %
    [InlineData(25, RuleResult.Pass)]  // 2.5 %
    [InlineData(30, RuleResult.Warn)]  // 3.0 %
    [InlineData(36, RuleResult.Fail)]  // 3.6 %
    [InlineData(2, RuleResult.Fail)]   // 0.2 %
    public void Keyword_density_bands(int times, RuleResult expected)
    {
        Assert.Equal(expected, Result(Perfect(content: Text(1000, times)), "KW_DENSITY"));
    }

    [Theory]
    [InlineData(0, RuleResult.Fail)]
    [InlineData(29, RuleResult.Warn)]
    [InlineData(30, RuleResult.Pass)]
    [InlineData(60, RuleResult.Pass)]
    [InlineData(70, RuleResult.Warn)]
    [InlineData(71, RuleResult.Fail)]
    public void Title_length_bands(int length, RuleResult expected)
    {
        var title = length == 0 ? null : ("đèn ngủ " + new string('a', 200))[..length];
        Assert.Equal(expected, Result(Perfect(title: title), "TITLE_LENGTH"));
    }

    [Theory]
    [InlineData(0, RuleResult.Fail)]
    [InlineData(49, RuleResult.Fail)]
    [InlineData(50, RuleResult.Warn)]
    [InlineData(120, RuleResult.Pass)]
    [InlineData(160, RuleResult.Pass)]
    [InlineData(180, RuleResult.Warn)]
    [InlineData(181, RuleResult.Fail)]
    public void Meta_length_bands(int length, RuleResult expected)
    {
        var meta = length == 0 ? null : ("đèn ngủ " + new string('a', 300))[..length];
        Assert.Equal(expected, Result(Perfect(meta: meta ?? string.Empty), "META_LENGTH"));
    }

    [Fact]
    public void H1_count()
    {
        Assert.Equal(RuleResult.Fail, Result(Perfect(h1: []), "SINGLE_H1"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(h1: ["a", "b"]), "SINGLE_H1"));
    }

    [Theory]
    [InlineData(299, RuleResult.Fail)]
    [InlineData(300, RuleResult.Warn)]
    [InlineData(599, RuleResult.Warn)]
    [InlineData(600, RuleResult.Pass)]
    public void Content_length_bands(int words, RuleResult expected)
    {
        Assert.Equal(expected, Result(Perfect(content: Text(words, 3)), "CONTENT_LENGTH"));
    }

    [Fact]
    public void Image_alt_coverage()
    {
        Assert.Equal(RuleResult.NotApplicable, Result(Perfect(alts: []), "IMAGES_ALT"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(alts: ["a", "b", "c", "d", " "]), "IMAGES_ALT"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(alts: ["a", "b", "c", null, ""]), "IMAGES_ALT"));
    }

    [Fact]
    public void Links_url_canonical_and_indexing()
    {
        Assert.Equal(RuleResult.Warn, Result(Perfect(internalLinks: 2), "INTERNAL_LINKS"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(internalLinks: 0), "INTERNAL_LINKS"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(externalLinks: 0), "EXTERNAL_LINKS"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(url: "https://a.com/den-ngu/" + new string('x', 70)), "URL_LENGTH"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(url: "https://a.com/den-ngu/" + new string('x', 110)), "URL_LENGTH"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(canonical: null), "CANONICAL"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(noindex: true), "INDEXABLE"));
    }

    [Fact]
    public void Paragraph_length()
    {
        Assert.Equal(RuleResult.NotApplicable, Result(Perfect(paragraphs: []), "SHORT_PARAGRAPHS"));
        Assert.Equal(RuleResult.Warn, Result(Perfect(paragraphs: [151, 160, 20]), "SHORT_PARAGRAPHS"));
        Assert.Equal(RuleResult.Fail, Result(Perfect(paragraphs: [151, 160, 170]), "SHORT_PARAGRAPHS"));
    }

    [Fact]
    public void Sentence_length()
    {
        Assert.Equal(RuleResult.Fail, Result(Perfect(content: Text(700, 7, wordsPerSentence: 40)), "SENTENCE_LENGTH"));
        var mixed = Text(310, 3, wordsPerSentence: 31) + " " + Text(400, 4); // 10 long + 40 short = 20 %
        Assert.Equal(RuleResult.Pass, Result(Perfect(content: mixed), "SENTENCE_LENGTH"));
        var third = Text(310, 3, wordsPerSentence: 31) + " " + Text(200, 2); // 10 long + 20 short = 33 %
        Assert.Equal(RuleResult.Warn, Result(Perfect(content: third), "SENTENCE_LENGTH"));
    }

    [Fact]
    public void Score_weights_pass_warn_fail_and_skips_not_applicable()
    {
        RuleCheck[] checks =
        [
            new("TITLE_LENGTH", RuleResult.Pass, ""),   // 5
            new("CONTENT_LENGTH", RuleResult.Warn, ""), // 6 × 0.5
            new("INDEXABLE", RuleResult.Fail, ""),      // 8 × 0
            new("CANONICAL", RuleResult.NotApplicable, ""),
        ];

        Assert.Equal(42, SeoRules.Score(checks)); // 8 / 19 = 42.1 %
    }

    [Fact]
    public void Every_check_has_a_vietnamese_detail()
    {
        Assert.All(SeoRules.Evaluate(Perfect(title: null, h1: []), Keyword, false), c => Assert.False(string.IsNullOrWhiteSpace(c.Detail)));
    }

    [Fact]
    public void Version_is_2() => Assert.Equal(2, SeoRules.Version);

    [Theory]
    [InlineData(6, RuleResult.Pass)]
    [InlineData(3, RuleResult.Warn)]
    [InlineData(2, RuleResult.Fail)]
    public void Lsi_coverage_thresholds(int found, RuleResult expected)
    {
        var lsi = Enumerable.Range(1, 12).Select(i => $"cụm số{i} riêng").ToList();
        var content = Text(700, 7) + " " + string.Join(". ", lsi.Take(found).Select(l => l.ToUpperInvariant()));

        var check = SeoRules.Evaluate(Perfect(content: content), Keyword, false, lsi).Single(c => c.Code == "KW_LSI_COVERAGE");

        Assert.Equal(expected, check.Result);
        Assert.StartsWith($"{found}/12 LSI", check.Detail);
    }

    [Fact]
    public void Lsi_coverage_not_applicable_without_lsi_or_for_guessed_keyword()
    {
        static RuleCheck Lsi(IReadOnlyList<string>? lsi, string? keyword = Keyword) =>
            SeoRules.Evaluate(Perfect(), keyword, false, lsi).Single(c => c.Code == "KW_LSI_COVERAGE");

        Assert.Equal(RuleResult.NotApplicable, Lsi(null).Result);
        Assert.Equal("Từ khóa chưa có LSI trong kho.", Lsi([]).Detail);
        Assert.Equal(RuleResult.NotApplicable, Lsi(["gỗ"], keyword: null).Result);
        Assert.Equal(100, SeoRules.Score(SeoRules.Evaluate(Perfect(), Keyword, false, [])));
    }

    [Fact]
    public void Lsi_detail_lists_at_most_five_missing()
    {
        string[] lsi = ["đèn ngủ", "gỗ óc chó", "ánh sáng vàng", "phòng ngủ", "đèn bàn", "quà tặng", "cho bé", "tiết kiệm điện"];

        var all = SeoRules.Evaluate(Perfect(content: "gỗ óc chó"), Keyword, false, lsi).Single(c => c.Code == "KW_LSI_COVERAGE");
        var full = SeoRules.Evaluate(Perfect(content: string.Join(" ", lsi)), Keyword, false, lsi).Single(c => c.Code == "KW_LSI_COVERAGE");

        Assert.Equal("1/8 LSI: thiếu đèn ngủ, ánh sáng vàng, phòng ngủ, đèn bàn, quà tặng…", all.Detail);
        Assert.Equal("8/8 LSI", full.Detail);
    }
}
