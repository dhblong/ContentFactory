using System.Text;
using ContentFactory.Keywords.Domain;

namespace ContentFactory.Keywords.Tests.Domain;

public sealed class KeywordJunkTests
{
    [Theory]
    [InlineData("https://abc.vn/den")]
    [InlineData("www.abc.com")]
    [InlineData("shopee.vn đèn ngủ")]
    [InlineData("a@b.com")]
    [InlineData("site:abc.vn")]
    [InlineData("inurl:den ngu")]
    [InlineData("đèn ngủ 😍")]
    [InlineData("@@đèn ngủ")]
    [InlineData("#denngu")]
    [InlineData("đèn #1")]
    [InlineData("đèn c#ngu")]
    [InlineData("abc#")]
    [InlineData("shop.net")]
    [InlineData("myasp.net")]
    [InlineData("https://asp.net")]
    [InlineData("đèn|ngủ")]
    [InlineData("灯 ngủ")]
    [InlineData("лампа")]
    [InlineData("12345")]
    [InlineData("0912 345 678")]
    [InlineData("---")]
    [InlineData("đèn!!!")]
    public void Strange_keywords_are_caught(string text) => Assert.True(KeywordJunk.IsStrange(KeywordText.Clean(text)));

    [Theory]
    [InlineData("đèn led 12v")]
    [InlineData("kệ 1.5m")]
    [InlineData("bóng e27")]
    [InlineData("tranh 40x60")]
    [InlineData("tranh 40×60")]
    [InlineData("tivi 55\"")]
    [InlineData("đèn 1m2 & kệ")]
    [InlineData("phòng 20m²")]
    [InlineData("tỷ lệ 1:100")]
    [InlineData("giảm 50%")]
    [InlineData("đèn ngủ là gì?")]
    [InlineData("đèn led 1000w")]
    [InlineData("tranh 40*60")]
    [InlineData("học asp.net core")]
    [InlineData("VB.NET cơ bản")]
    [InlineData("lập trình c#")]
    [InlineData("C# cơ bản")]
    [InlineData("tivi 55”")]
    [InlineData("tivi 55″")]
    [InlineData("“đèn ngủ” giá rẻ")]
    [InlineData("cửa nhôm 90º")]
    [InlineData("ống 1½ inch")]
    [InlineData("đèn 5m~10m")]
    [InlineData("đèn ngủ — đẹp")]
    [InlineData("đèn ngủ\u200B")]
    [InlineData("\uFEFFđèn ngủ")]
    public void Ordinary_keywords_with_numbers_and_units_are_kept(string text) => Assert.False(KeywordJunk.IsStrange(KeywordText.Clean(text)));

    [Fact]
    public void Clean_drops_invisible_characters_so_copies_are_duplicates() =>
        Assert.Equal("đèn ngủ", KeywordText.Clean("\uFEFFđèn\u200B ngủ\u2060"));

    [Fact]
    public void Decomposed_vietnamese_is_not_strange() =>
        Assert.False(KeywordJunk.IsStrange(KeywordText.Clean("đèn ngủ gỗ".Normalize(NormalizationForm.FormD))));
}
