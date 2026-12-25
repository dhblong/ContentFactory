using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public interface IPromptLibrary
{
    Task<PromptRecipe?> GetRecipeAsync(PromptContentType contentType, CancellationToken ct);
    Task<IReadOnlyList<PromptBlock>> GetBlocksAsync(PromptContentType contentType, CancellationToken ct);
    Task<IReadOnlyList<VariationAxis>> GetAxesAsync(PromptContentType contentType, CancellationToken ct);
}
