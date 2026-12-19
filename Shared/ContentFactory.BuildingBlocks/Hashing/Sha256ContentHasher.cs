using System.Security.Cryptography;
using System.Text;

namespace ContentFactory.BuildingBlocks.Hashing;

public sealed class Sha256ContentHasher : IContentHasher
{
    public string Hash(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var bytes = Encoding.UTF8.GetBytes(content.Normalize(NormalizationForm.FormC));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
