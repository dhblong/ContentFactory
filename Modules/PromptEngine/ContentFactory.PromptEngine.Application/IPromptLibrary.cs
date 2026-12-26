using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

/// <summary>Chữ trả về luôn xuống dòng bằng \n; khối và trục luôn theo cùng một thứ tự.</summary>
public interface IPromptLibrary
{
    Task<PromptRecipe?> GetRecipeAsync(PromptContentType contentType, CancellationToken ct);

    Task<IReadOnlyList<PromptBlock>> ListBlocksAsync(CancellationToken ct);

    Task<IReadOnlyList<VariationAxis>> ListAxesAsync(CancellationToken ct);

    /// <param name="content">Null là quay về mặc định.</param>
    Task SaveBlockAsync(Guid id, string? content, CancellationToken ct);

    /// <param name="values">Null là quay về mặc định.</param>
    Task SaveAxisAsync(Guid id, IReadOnlyList<string>? values, CancellationToken ct);
}
