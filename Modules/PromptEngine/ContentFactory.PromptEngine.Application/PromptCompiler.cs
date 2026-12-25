using System.Text;
using System.Text.RegularExpressions;
using ContentFactory.BuildingBlocks.Hashing;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.PromptEngine.Domain;

namespace ContentFactory.PromptEngine.Application;

public sealed partial class PromptCompiler(IContentHasher hasher) : IPromptCompiler
{
    public Result<CompiledPrompt> Compile(
        PromptContext context,
        PromptRecipe recipe,
        IReadOnlyList<PromptBlock> blocks,
        IReadOnlyDictionary<string, string> axisValues,
        IReadOnlyDictionary<PromptSlot, Guid> blockIds,
        string seed)
    {
        var variables = BuildVariables(context, axisValues);
        foreach (var slot in recipe.Slots.Where(s => s.Required))
        {
            if (!blockIds.ContainsKey(slot.Slot) || blocks.All(b => b.Id != blockIds[slot.Slot]))
            {
                return Result.Failure<CompiledPrompt>(PromptEngineErrors.MissingVariable);
            }
        }

        string Join(params PromptSlot[] slots) =>
            string.Join("\n\n", slots.Select(s => RenderSlot(blocks, blockIds, s, variables).Trim()).Where(s => s.Length > 0));

        var system = Join(PromptSlot.Role, PromptSlot.Context, PromptSlot.Tone);
        var user = Join(PromptSlot.Task, PromptSlot.Constraints, PromptSlot.OutputFormat, PromptSlot.Example);
        var fingerprint = hasher.Hash($"{seed}\0{system}\0{user}");
        var tokenEstimate = (system.Length + user.Length + 2) / 4;

        return Result.Success(new CompiledPrompt(
            system,
            user,
            null,
            new CombinationKey(context.Topic.Normalize(NormalizationForm.FormC), axisValues, blockIds),
            fingerprint,
            tokenEstimate));
    }

    private static IReadOnlyDictionary<string, string> BuildVariables(PromptContext context, IReadOnlyDictionary<string, string> axisValues)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["topic"] = context.Topic,
            ["content_type"] = ContentTypeName(context.ContentType),
            ["language"] = context.Language,
            ["goal"] = context.Goal ?? string.Empty,
            ["tone"] = context.Tone ?? string.Empty,
            // Khối prompt dùng {{variation}} nên thêm trục mới không phải sửa khối, và tên trục có dấu vẫn dùng được.
            ["variation"] = string.Join('\n', axisValues.Select(v => $"- {v.Key}: {v.Value}")),
        };
        foreach (var value in axisValues)
        {
            values[value.Key] = value.Value;
        }

        if (context.Variables is not null)
        {
            foreach (var value in context.Variables)
            {
                values[value.Key] = value.Value;
            }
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
        {
            var key = match.Groups["key"].Value;
            return variables.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                ? match.Groups["body"].Value
                : string.Empty;
        });

        return VariablePattern().Replace(rendered, match =>
            variables.TryGetValue(match.Groups["key"].Value, out var value)
                ? value
                : string.Empty);
    }

    [GeneratedRegex(@"\{\{#if:(?<key>[^}]+)\}\}(?<body>[\s\S]*?)\{\{/if:\k<key>\}\}")]
    private static partial Regex ConditionalPattern();

    [GeneratedRegex(@"\{\{(?<key>[A-Za-z][A-Za-z0-9_]*)\}\}")]
    private static partial Regex VariablePattern();
}
