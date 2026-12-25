using System.Text;
using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public sealed class BalancedRoundRobinStrategy(IContentHasher hasher) : ICombinationStrategy
{
    public IReadOnlyList<IReadOnlyDictionary<string, string>> Plan(
        IReadOnlyList<VariationAxis> axes,
        int variantCount,
        string topic,
        PromptContentType contentType,
        string seed)
    {
        if (axes.Count == 0)
        {
            return [new Dictionary<string, string>()];
        }

        var result = new List<IReadOnlyDictionary<string, string>>(variantCount);
        var topicHash = hasher.Hash($"{seed}\0{contentType}\0{topic}".Normalize(NormalizationForm.FormC));
        var topicOffset = Convert.ToUInt32(topicHash[..8], 16);

        for (var variant = 0; variant < variantCount; variant++)
        {
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var axisIndex = 0; axisIndex < axes.Count; axisIndex++)
            {
                var axis = axes[axisIndex];
                if (axis.Values.Count == 0)
                {
                    continue;
                }

                var weighted = Expand(axis.Values);
                // Tính bằng long: băm 32 bit không dấu cộng thêm vẫn không âm.
                var index = (int)(((long)topicOffset + axisIndex + variant) % weighted.Count);
                values[axis.Name] = weighted[index].Text;
            }

            result.Add(values);
        }

        return result;
    }

    private static IReadOnlyList<VariationValue> Expand(IReadOnlyList<VariationValue> values)
    {
        var expanded = new List<VariationValue>();
        foreach (var value in values)
        {
            var weight = Math.Clamp(value.Weight, 1, 100);
            for (var i = 0; i < weight; i++)
            {
                expanded.Add(value);
            }
        }

        return expanded;
    }
}
