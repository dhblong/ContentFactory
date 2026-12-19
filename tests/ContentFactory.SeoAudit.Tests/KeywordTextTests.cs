using System.Text;
using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Tests;

public sealed class KeywordTextTests
{
    [Fact]
    public void Matching_ignores_case_but_not_diacritics()
    {
        Assert.True(KeywordText.Contains("Mua ĐÈN NGỦ giá rẻ", "đèn ngủ"));
        Assert.False(KeywordText.Contains("Mua den ngu gia re", "đèn ngủ"));
    }

    [Fact]
    public void Decomposed_and_composed_unicode_match()
    {
        var decomposed = "Đèn ngủ".Normalize(NormalizationForm.FormD);

        Assert.True(KeywordText.Contains($"Mua {decomposed} đẹp", "đèn ngủ"));
    }

    [Fact]
    public void Matching_is_whole_phrase_on_word_boundaries()
    {
        Assert.True(KeywordText.Contains("đèn ngủ, gỗ", "đèn ngủ"));
        Assert.False(KeywordText.Contains("đèn ngủgỗ", "đèn ngủ"));
        Assert.False(KeywordText.Contains("đèn đẹp ngủ", "đèn ngủ"));
    }

    [Fact]
    public void Occurrences_are_counted_without_overlap()
    {
        Assert.Equal(3, KeywordText.CountOccurrences("Đèn ngủ. đèn ngủ gỗ; ĐÈN NGỦ", "đèn ngủ"));
        Assert.Equal(0, KeywordText.CountOccurrences(null, "đèn ngủ"));
    }

    [Theory]
    [InlineData("đèn ngủ", "den-ngu")]
    [InlineData("  Đèn   NGỦ gỗ! ", "den-ngu-go")]
    [InlineData("Tủ  quần áo 2 cánh", "tu-quan-ao-2-canh")]
    public void Slug_drops_diacritics_and_joins_words_with_dashes(string text, string slug)
    {
        Assert.Equal(slug, KeywordText.Slug(text));
    }

    [Fact]
    public void Words_are_counted_by_whitespace()
    {
        Assert.Equal(4, KeywordText.CountWords("  đèn  ngủ\ngỗ\tđẹp "));
        Assert.Equal(0, KeywordText.CountWords("   "));
    }
}
