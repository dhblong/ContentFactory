using ContentFactory.ContentGeneration.Domain;

namespace ContentFactory.ContentGeneration.Tests;

public sealed class ArticleTextTests
{
    [Theory]
    [InlineData("# Đèn ngủ\nMeta description: Mô tả\n\n## Mục\nNội dung")]
    [InlineData("<think>nghĩ # gì\n</think>\n# Đèn ngủ\r\n**Meta description:** Mô tả\r\n\r\n## Mục\r\nNội dung")]
    [InlineData("```markdown\n# Đèn ngủ\nMeta description: Mô tả\n## Mục\nNội dung\n```")]
    [InlineData("Dưới đây là bài viết:\n\n# **Đèn ngủ**\n\n*Meta description: Mô tả*\n\n## Mục\nNội dung")]
    [InlineData("Meta description: Mô tả\n# Đèn ngủ\n## Mục\nNội dung")]
    public void Splits_title_meta_and_body(string reply) =>
        Assert.Equal(new ArticleText("Đèn ngủ", "Mô tả", "## Mục\nNội dung"), ArticleText.Parse(reply, plain: false));

    [Fact]
    public void Missing_parts_stay_missing_and_code_inside_the_article_is_kept()
    {
        const string text = "Mở bài\n\n```\n# ghi chú\n```\n\nHết";
        var many = string.Concat(Enumerable.Repeat("dòng\n", 20)) + text;

        Assert.Equal(new ArticleText(null, null, many), ArticleText.Parse(many, plain: false));
        Assert.Equal("", ArticleText.Parse("<think>dở dang", plain: false).Body);
    }

    [Fact]
    public void Social_post_is_kept_whole_and_markdown_joins_the_parts()
    {
        Assert.Equal(new ArticleText(null, null, "# denngu đẹp quá"), ArticleText.Parse("# denngu đẹp quá", plain: true));
        Assert.Equal("# T\n\nMeta description: M\n\nB", new ArticleText("T", "M", "B").ToMarkdown());
        Assert.Equal(4, ArticleText.CountWords("## Đèn ngủ - rất đẹp"));
    }

    [Fact]
    public void Good_article_has_no_notes()
    {
        var article = new ArticleText("Đèn ngủ đẹp cho phòng nhỏ", "Mô tả", "**Đèn ngủ** đẹp là " + Words(96));

        Assert.Empty(ArticleChecks.Inspect(article, "đèn NGỦ", 100, social: false));
    }

    [Fact]
    public void Every_problem_is_listed()
    {
        var article = new ArticleText(new string('a', 61), new string('b', 156), "Mở bài [CẦN KIỂM TRA: giá] và [cần kiểm tra: size] " + Words(150));

        Assert.Equal(
            ["Tiêu đề dài 61 ký tự", "Meta dài 156 ký tự", "Dài 161 từ, yêu cầu 100", "Tiêu đề thiếu từ khóa chính", "Mở bài thiếu từ khóa chính", "2 chỗ cần kiểm tra"],
            ArticleChecks.Inspect(article, "đèn ngủ", 100, social: false));
        Assert.Equal(["Thiếu tiêu đề", "Thiếu meta description"], ArticleChecks.Inspect(new ArticleText(null, null, "a"), null, null, social: false));
        Assert.Empty(ArticleChecks.Inspect(new ArticleText(null, null, "a"), "đèn", null, social: true));
    }

    [Fact]
    public void Duplicates_are_found_by_title_or_by_shared_sentences()
    {
        var shared = Words(60);
        var found = ArticleChecks.FindDuplicates(
        [
            new("Đèn ngủ!", null, Words(80, "a")),
            new("đèn  ngủ", null, Words(80, "b")),
            new("Ba", null, shared + " " + Words(60, "c")),
            new("Bốn", null, Words(60, "d") + " " + shared),
            new("Năm", null, Words(80, "e")),
            new("Sáu", null, "ngắn"),
            new("Bảy", null, "ngắn"),
        ]);

        Assert.Equal([(0, 1), (1, 0), (2, 3), (3, 2)], found.OrderBy(f => f.Key).Select(f => (f.Key, f.Value)));
    }

    private static string Words(int count, string prefix = "từ") => string.Join(' ', Enumerable.Range(0, count).Select(i => $"{prefix}{i}"));
}
