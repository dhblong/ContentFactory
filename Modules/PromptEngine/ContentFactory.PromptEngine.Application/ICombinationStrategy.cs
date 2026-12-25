using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public interface ICombinationStrategy
{
    IReadOnlyList<IReadOnlyDictionary<string, string>> Plan(
        IReadOnlyList<VariationAxis> axes,
        int variantCount,
        string topic,
        PromptContentType contentType,
        string seed);
}
