namespace ContentFactory.PromptEngine.Domain;

public enum PromptContentType
{
    Social,
    Seo,
    LongForm,
}

/// <summary>Theo đúng thứ tự ghép vào prompt: ba phần đầu là System, các phần sau là User.</summary>
public enum PromptSlot
{
    Role,
    Context,
    Tone,
    Task,
    Constraints,
    OutputFormat,
    Example,
}

/// <param name="CustomContent">Bản người dùng sửa; null là đang dùng mặc định.</param>
public sealed record PromptBlock(
    Guid Id, PromptSlot Slot, string DefaultContent, IReadOnlySet<PromptContentType> ContentTypes, string? CustomContent = null)
{
    public string Content => CustomContent ?? DefaultContent;
}

/// <param name="CustomValues">Bản người dùng sửa; null là đang dùng mặc định.</param>
public sealed record VariationAxis(
    Guid Id, string Name, IReadOnlyList<string> DefaultValues, IReadOnlySet<PromptContentType> ContentTypes, IReadOnlyList<string>? CustomValues = null)
{
    public IReadOnlyList<string> Values => CustomValues ?? DefaultValues;
}

public sealed record PromptRecipeSlot(PromptSlot Slot, bool Required, IReadOnlySet<Guid> BlockIds);

public sealed record PromptRecipe(Guid Id, PromptContentType ContentType, IReadOnlyList<PromptRecipeSlot> Slots, int Version);

public sealed record PromptContext(
    string Topic,
    PromptContentType ContentType,
    string Language,
    string? Goal,
    string? Tone,
    IReadOnlyDictionary<string, string>? Variables = null);

public sealed record CompiledPrompt(string System, string User);
