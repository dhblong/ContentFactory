using System.Text;
using ContentFactory.BuildingBlocks.Hashing;

namespace ContentFactory.BuildingBlocks.Tests;

public sealed class Sha256ContentHasherTests
{
    private readonly IContentHasher _hasher = new Sha256ContentHasher();

    [Theory]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    public void Hash_matches_known_sha256_vectors(string content, string expected)
    {
        Assert.Equal(expected, _hasher.Hash(content));
    }

    [Fact]
    public void Hash_is_64_lowercase_hex_characters()
    {
        var hash = _hasher.Hash("Nội dung bài viết");

        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void Hash_treats_nfc_and_nfd_vietnamese_as_the_same_text()
    {
        const string text = "Trang trí nhà cửa đẹp";

        Assert.Equal(
            _hasher.Hash(text.Normalize(NormalizationForm.FormC)),
            _hasher.Hash(text.Normalize(NormalizationForm.FormD)));
    }

    [Fact]
    public void Hash_differs_for_different_content()
    {
        Assert.NotEqual(_hasher.Hash("Bài viết 1"), _hasher.Hash("Bài viết 2"));
    }

    [Fact]
    public void Hash_null_throws()
    {
        Assert.Throws<ArgumentNullException>(() => _hasher.Hash(null!));
    }
}
