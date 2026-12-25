using ContentFactory.BuildingBlocks.Results;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public sealed class PromptEngineService(
    IPromptLibrary library,
    ICombinationStrategy strategy,
    IPromptCompiler compiler)
{
    public async Task<Result<IReadOnlyList<CompiledPrompt>>> CompileAsync(
        PromptContext context,
        int variantCount,
        string seed,
        CancellationToken ct)
    {
        var many = await CompileManyAsync(context.ContentType, [context], variantCount, seed, ct);
        return many.IsSuccess ? Result.Success(many.Value[0]) : Result.Failure<IReadOnlyList<CompiledPrompt>>(many.Error);
    }

    /// <summary>Như <see cref="CompileAsync"/> cho nhiều bài cùng loại; thư viện prompt chỉ đọc một lần.</summary>
    public async Task<Result<IReadOnlyList<IReadOnlyList<CompiledPrompt>>>> CompileManyAsync(
        PromptContentType contentType,
        IReadOnlyList<PromptContext> contexts,
        int variantCount,
        string seed,
        CancellationToken ct)
    {
        if (variantCount is < 1 or > 20)
        {
            return Result.Failure<IReadOnlyList<IReadOnlyList<CompiledPrompt>>>(PromptEngineErrors.InvalidVariantCount);
        }

        var recipe = await library.GetRecipeAsync(contentType, ct);
        if (recipe is null)
        {
            return Result.Failure<IReadOnlyList<IReadOnlyList<CompiledPrompt>>>(PromptEngineErrors.RecipeNotFound);
        }

        var blocks = await library.GetBlocksAsync(contentType, ct);
        // Trục biến thể chỉ để các bản của cùng một bài khác nhau; một bản thì để kiểu bài quyết định.
        var axes = variantCount == 1 ? [] : await library.GetAxesAsync(contentType, ct);
        var all = new List<IReadOnlyList<CompiledPrompt>>(contexts.Count);
        foreach (var context in contexts)
        {
            var compiled = new List<CompiledPrompt>(variantCount);
            foreach (var axisValues in strategy.Plan(axes, variantCount, context.Topic, contentType, seed))
            {
                var blockIds = SelectBlocks(recipe, blocks, context, axisValues, seed);
                var result = compiler.Compile(context, recipe, blocks, axisValues, blockIds, seed);
                if (result.IsFailure)
                {
                    return Result.Failure<IReadOnlyList<IReadOnlyList<CompiledPrompt>>>(result.Error);
                }

                compiled.Add(result.Value);
            }

            all.Add(compiled);
        }

        return Result.Success<IReadOnlyList<IReadOnlyList<CompiledPrompt>>>(all);
    }

    private static IReadOnlyDictionary<PromptSlot, Guid> SelectBlocks(
        PromptRecipe recipe,
        IReadOnlyList<PromptBlock> blocks,
        PromptContext context,
        IReadOnlyDictionary<string, string> axisValues,
        string seed)
    {
        var result = new Dictionary<PromptSlot, Guid>();
        foreach (var slot in recipe.Slots)
        {
            var candidates = blocks
                .Where(b => b.Slot == slot.Slot && b.ContentTypes.Contains(context.ContentType))
                .Where(b => slot.BlockIds.Count == 0 || slot.BlockIds.Contains(b.Id))
                .OrderBy(b => b.Id)
                .ToArray();
            if (candidates.Length > 0)
            {
                var key = $"{context.Topic}\0{seed}\0{slot.Slot}\0{string.Join("|", axisValues.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}"))}";
                var index = DeterministicIndex(key, candidates.Length);
                result[slot.Slot] = candidates[index].Id;
            }
        }

        return result;
    }

    private static int DeterministicIndex(string key, int count)
    {
        var hash = new BuildingBlocks.Hashing.Sha256ContentHasher().Hash(key);
        return (int)(Convert.ToUInt32(hash[..8], 16) % (uint)count);
    }
}
