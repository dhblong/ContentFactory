using ContentFactory.BuildingBlocks.Results;
using System.Text;

namespace ContentFactory.PromptEngine.Domain;

public enum PromptContentType
{
    Social,
    Seo,
    LongForm,
}

public enum PromptSlot
{
    Role,
    Context,
    Task,
    Constraints,
    Tone,
    OutputFormat,
    Example,
}

public sealed record PromptBlock
{
    private PromptBlock(Guid id, PromptSlot slot, string content, IReadOnlySet<PromptContentType> contentTypes, int version)
    {
        Id = id;
        Slot = slot;
        Content = content;
        ContentTypes = contentTypes;
        Version = version;
    }

    public Guid Id { get; }
    public PromptSlot Slot { get; }
    public string Content { get; }
    public IReadOnlySet<PromptContentType> ContentTypes { get; }
    public int Version { get; }

    public static Result<PromptBlock> Create(PromptSlot slot, string content, IEnumerable<PromptContentType> contentTypes)
    {
        content = content?.Trim() ?? string.Empty;
        var types = contentTypes?.Distinct().ToHashSet() ?? [];
        Error? error = content.Length == 0
            ? PromptEngineErrors.BlockContentRequired
            : types.Count == 0
                ? PromptEngineErrors.BlockContentTypeRequired
                : null;

        return error is null
            ? Result.Success(new PromptBlock(Guid.NewGuid(), slot, content, types, 1))
            : Result.Failure<PromptBlock>(error);
    }

    public static PromptBlock Rehydrate(Guid id, PromptSlot slot, string content, IEnumerable<PromptContentType> contentTypes, int version) =>
        new(id, slot, content, contentTypes.Distinct().ToHashSet(), version);
}

public sealed record VariationValue(string Text, int Weight = 1);

public sealed record VariationAxis(Guid Id, string Name, IReadOnlyList<VariationValue> Values);

public sealed record PromptRecipeSlot(PromptSlot Slot, bool Required, IReadOnlySet<Guid> BlockIds);

public sealed record PromptRecipe(Guid Id, PromptContentType ContentType, IReadOnlyList<PromptRecipeSlot> Slots, int Version);

public sealed record PromptContext(
    string Topic,
    PromptContentType ContentType,
    string Language,
    string? Goal,
    string? Tone,
    IReadOnlyDictionary<string, string>? Variables = null);

public sealed record CombinationKey(
    string TopicKey,
    IReadOnlyDictionary<string, string> AxisValues,
    IReadOnlyDictionary<PromptSlot, Guid> BlockIds);

public sealed record CompiledPrompt(
    string System,
    string User,
    string? ResponseSchema,
    CombinationKey CombinationKey,
    string Fingerprint,
    int EstimatedTokens);
