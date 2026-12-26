using System.Text;
using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

/// <summary>Mỗi bản lấy giá trị kế tiếp ở mọi trục nên các giá trị được chia đều, và không tổ hợp nào lặp lại khi chưa dùng hết.</summary>
public sealed class BalancedRoundRobinStrategy(IContentHasher hasher) : ICombinationStrategy
{
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Plan(
        IReadOnlyList<VariationAxis> axes,
        int variantCount,
        string topic,
        PromptContentType contentType,
        string seed)
    {
        axes = [.. axes.Where(a => a.Values.Count > 0)];
        if (axes.Count == 0)
        {
            return [new Dictionary<string, string>()];
        }

        var topicHash = hasher.Hash($"{seed}\0{contentType}\0{topic}".Normalize(NormalizationForm.FormC));
        long start = Convert.ToUInt32(topicHash[..8], 16);
        var sizes = axes.Select(a => a.Values.Count).ToArray();
        var total = sizes.Aggregate(1L, (all, size) => all * size);

        // Cùng tiến một bước ở mọi trục thì lặp lại sau BCNN các độ dài; khi đó lệch các trục đi để sang nhóm tổ hợp chưa dùng.
        var period = sizes.Aggregate(1L, (all, size) => Lcm(all, size));
        var used = new HashSet<string>(StringComparer.Ordinal);
        long shift = 0;
        var result = new List<IReadOnlyDictionary<string, string>>(variantCount);
        for (long variant = 0; variant < variantCount; variant++)
        {
            if (variant % total == 0)
            {
                used.Clear();
                shift = 0;
            }

            var indexes = Indexes(variant, shift);
            while (!used.Add(string.Join(',', indexes)))
            {
                indexes = Indexes(variant, ++shift);
            }

            result.Add(axes.Select((axis, i) => (axis.Name, Text: axis.Values[indexes[i]])).ToDictionary(v => v.Name, v => v.Text, StringComparer.Ordinal));
        }

        return result;

        int[] Indexes(long variant, long shifted)
        {
            var indexes = new int[sizes.Length];
            for (var i = 0; i < sizes.Length; i++)
            {
                indexes[i] = (int)((start + i + (variant % period) + (shifted % sizes[i])) % sizes[i]);
                shifted /= sizes[i];
            }

            return indexes;
        }
    }

    private static long Lcm(long a, long b)
    {
        var (x, y) = (a, b);
        while (y != 0)
        {
            (x, y) = (y, x % y);
        }

        return a / x * b;
    }
}
