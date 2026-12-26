using System.Text.RegularExpressions;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public sealed partial class PromptCompiler : IPromptCompiler
{
    public Result<CompiledPrompt> Compile(
        PromptContext context,
        PromptRecipe recipe,
        IReadOnlyList<PromptBlock> blocks,
        IReadOnlyDictionary<string, string> axisValues,
        IReadOnlyDictionary<PromptSlot, Guid> blockIds)
    {
        var variables = BuildVariables(context, axisValues);
        foreach (var slot in recipe.Slots.Where(s => s.Required))
        {
            if (!blockIds.ContainsKey(slot.Slot) || blocks.All(b => b.Id != blockIds[slot.Slot]))
            {
                return Result.Failure<CompiledPrompt>(PromptEngineErrors.MissingBlock);
            }
        }

        string Join(params PromptSlot[] slots) =>
            string.Join("\n\n", slots.Select(s => RenderSlot(blocks, blockIds, s, variables).Trim()).Where(s => s.Length > 0));

        return Result.Success(new CompiledPrompt(
            Join(PromptSlot.Role, PromptSlot.Context, PromptSlot.Tone),
            Join(PromptSlot.Task, PromptSlot.Constraints, PromptSlot.OutputFormat, PromptSlot.Example)));
    }

    private static Dictionary<string, string> BuildVariables(PromptContext context, IReadOnlyDictionary<string, string> axisValues)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [PromptVariables.Topic] = context.Topic,
            [PromptVariables.ContentType] = ContentTypeName(context.ContentType),
            [PromptVariables.Language] = context.Language,
            [PromptVariables.Goal] = context.Goal ?? string.Empty,
            [PromptVariables.Tone] = context.Tone ?? string.Empty,
            // Khối dùng chung một biến cho mọi trục, nên tên trục có dấu và trục mới đều dùng được.
            [PromptVariables.Variation] = string.Join('\n', axisValues.Select(v => $"- {v.Key}: {v.Value}")),
        };
        foreach (var value in context.Variables ?? new Dictionary<string, string>())
        {
            values[value.Key] = value.Value;
        }

        return values;
    }

    private static string ContentTypeName(PromptContentType type) => type switch
    {
        PromptContentType.Social => "bài đăng mạng xã hội",
        PromptContentType.Seo => "bài viết chuẩn SEO cho website",
        _ => "bài viết dài chuyên sâu",
    };

    private static string RenderSlot(
        IReadOnlyList<PromptBlock> blocks,
        IReadOnlyDictionary<PromptSlot, Guid> blockIds,
        PromptSlot slot,
        IReadOnlyDictionary<string, string> variables)
    {
        if (!blockIds.TryGetValue(slot, out var id))
        {
            return string.Empty;
        }

        var block = blocks.FirstOrDefault(b => b.Id == id);
        return block is null ? string.Empty : Render(block.Content, variables);
    }

    private static string Render(string template, IReadOnlyDictionary<string, string> variables)
    {
        var rendered = ConditionalPattern().Replace(template, match =>
            variables.TryGetValue(match.Groups["key"].Value, out var value) && !string.IsNullOrWhiteSpace(value)
                ? match.Groups["body"].Value
                : string.Empty);

        return VariablePattern().Replace(rendered, match => variables.GetValueOrDefault(match.Groups["key"].Value, string.Empty));
    }

    [GeneratedRegex(@"\{\{#if:(?<key>[^}]+)\}\}(?<body>[\s\S]*?)\{\{/if:\k<key>\}\}")]
    private static partial Regex ConditionalPattern();

    [GeneratedRegex(@"\{\{(?<key>[A-Za-z][A-Za-z0-9_]*)\}\}")]
    private static partial Regex VariablePattern();
}
