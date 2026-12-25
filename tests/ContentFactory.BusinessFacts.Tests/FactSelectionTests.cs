using ContentFactory.BusinessFacts.Application;
using ContentFactory.BusinessFacts.Domain;

namespace ContentFactory.BusinessFacts.Tests;

public sealed class FactSelectionTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);

    private static FactDto Fact(string name, string usedFor = "", string content = "nội dung", DateOnly? review = null, bool active = true) =>
        new(Guid.NewGuid(), new FactInput(FactKind.Product, name, content, usedFor, null, review, active));

    private static ArticleFacts Select(ArticleTopic article, params FactDto[] facts) => new ProfileFacts("F20", BusinessInfo.Empty, facts, Today).Select(article);

    private static ArticleTopic Article(string title, string? main = null, string[]? secondary = null, Guid[]? pinned = null, Guid[]? excluded = null) =>
        new(title, main, secondary ?? [], pinned ?? [], excluded ?? []);

    [Theory]
    [InlineData("Cách chọn ĐÈN NGỦ đẹp", "đèn ngủ", true)]
    [InlineData("Cách chọn đèn đẹp", "đèn ngủ", false)]
    [InlineData("Mẹo bán hàng", "bàn", false)]
    [InlineData("Đèn-ngủ, giá rẻ", "đèn ngủ", true)]
    [InlineData("Bànăn gỗ", "bàn", false)]
    [InlineData("Đe\u0300n ngu\u0309", "đèn ngủ", true)]
    [InlineData("Kệ 120cm", "120", false)]
    [InlineData("Bất kỳ", "...", false)]
    public void Phrases_match_whole_words_and_keep_diacritics(string text, string phrase, bool expected) =>
        Assert.Equal(expected, BusinessFactRules.ContainsPhrase(text, phrase));

    [Fact]
    public void Facts_are_ordered_by_how_they_match_then_by_profile_order()
    {
        var all = Fact("Mọi bài");
        var secondary = Fact("Từ phụ", "đèn gỗ");
        var title = Fact("Tiêu đề", "phòng nhỏ");
        var main = Fact("Từ chính", "đèn khác, đèn ngủ");
        var main2 = Fact("Từ chính 2", "đèn ngủ");
        var pinned = Fact("Ghim", "bàn trà");
        var other = Fact("Lạc đề", "bàn ăn");
        var article = Article("Chọn đèn cho phòng nhỏ", "chọn đèn ngủ", ["đèn gỗ đẹp"], [pinned.Id]);

        var selected = Select(article, all, secondary, title, main, main2, pinned, other);

        Assert.Equal(["Ghim", "Từ chính", "Từ chính 2", "Tiêu đề", "Từ phụ", "Mọi bài"], selected.Used.Select(f => f.Data.Name));
        Assert.DoesNotContain("Lạc đề", selected.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Expired_inactive_and_removed_facts_are_never_sent_even_when_pinned()
    {
        var expired = Fact("Giá cũ", review: Today.AddDays(-1));
        var lastDay = Fact("Còn hạn", review: Today);
        var inactive = Fact("Tạm ngưng", active: false);
        var removed = Fact("Bị bỏ");

        var selected = Select(Article("Đèn", pinned: [expired.Id, inactive.Id, removed.Id], excluded: [removed.Id]), expired, lastDay, inactive, removed);

        Assert.Equal([lastDay], selected.Used);
        Assert.Equal([expired], selected.Expired);
        Assert.Equal("- Sản phẩm · Còn hạn: nội dung", selected.Text);
    }

    [Fact]
    public void A_fact_that_does_not_fit_is_left_out_whole_and_smaller_ones_still_go_in()
    {
        var big = Enumerable.Range(1, 4).Select(i => Fact($"Dài {i}", content: new string('a', 1_900))).ToArray();
        var small = Fact("Ngắn");

        var selected = Select(Article("Đèn"), [.. big, small]);

        Assert.Equal([big[0], big[1], big[2], small], selected.Used);
        Assert.Equal([big[3]], selected.TooLong);
        Assert.True(selected.Text.Length <= ProfileFacts.MaxCharsPerArticle);
    }

    [Fact]
    public void The_text_has_general_info_first_skips_blank_boxes_and_keeps_links()
    {
        var info = BusinessInfo.Empty with { Brand = "F20", Avoid = "rẻ nhất\nsố một" };
        var fact = new FactDto(Guid.NewGuid(), new FactInput(FactKind.Policy, "Bảo hành", "12 tháng\nĐổi mới", "", "https://f20.vn/bh", null));

        var text = new ProfileFacts("F20", info, [fact], Today).Select(Article("Đèn")).Text;

        Assert.Equal("- Thương hiệu: F20\n- Điều không được viết: rẻ nhất\n  số một\n- Chính sách · Bảo hành: 12 tháng\n  Đổi mới\n  Link: https://f20.vn/bh", text);
        Assert.Equal("", Select(Article("Đèn")).Text);
    }
}
