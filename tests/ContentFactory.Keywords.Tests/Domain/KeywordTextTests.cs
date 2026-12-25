using ContentFactory.Keywords.Domain;
using Xunit;

namespace ContentFactory.Keywords.Tests.Domain;

public sealed class KeywordTextTests
{
    [Fact]
    public void Lines_takes_the_first_cell_of_pasted_spreadsheet_rows_and_drops_blank_lines()
    {
        var lines = KeywordText.Lines("đèn ngủ\t1200\tCao\r\n\r\n  \t5\nđèn bàn\n   \n");

        Assert.Equal(["đèn ngủ", "đèn bàn"], lines);
    }

    [Fact]
    public void Clean_trims_and_collapses_whitespace()
    {
        Assert.Equal("đèn ngủ gỗ", KeywordText.Clean("  đèn   ngủ\tgỗ "));
    }

    [Fact]
    public void Key_treats_decomposed_and_composed_vietnamese_as_equal()
    {
        Assert.Equal(KeywordText.Key("đèn"), KeywordText.Key("đe\u0300n"));
    }

    [Fact]
    public void Key_ignores_case()
    {
        Assert.Equal(KeywordText.Key("đèn ngủ"), KeywordText.Key("Đèn Ngủ"));
    }

    [Fact]
    public void Empty_text_is_invalid()
    {
        Assert.False(KeywordText.IsValid(KeywordText.Clean("   ")));
    }

    [Fact]
    public void Length_limit_is_80_characters()
    {
        Assert.True(KeywordText.IsValid(new string('a', 80)));
        Assert.False(KeywordText.IsValid(new string('a', 81)));
    }

    [Fact]
    public void Word_limit_is_10_words()
    {
        Assert.True(KeywordText.IsValid(string.Join(' ', Enumerable.Repeat("a", 10))));
        Assert.False(KeywordText.IsValid(string.Join(' ', Enumerable.Repeat("a", 11))));
    }
}
