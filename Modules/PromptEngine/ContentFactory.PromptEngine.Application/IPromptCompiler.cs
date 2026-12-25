using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public interface IPromptCompiler
{
    ContentFactory.BuildingBlocks.Results.Result<CompiledPrompt> Compile(
        PromptContext context,
        PromptRecipe recipe,
        IReadOnlyList<PromptBlock> blocks,
        IReadOnlyDictionary<string, string> axisValues,
        IReadOnlyDictionary<PromptSlot, Guid> blockIds,
        string seed);
}
