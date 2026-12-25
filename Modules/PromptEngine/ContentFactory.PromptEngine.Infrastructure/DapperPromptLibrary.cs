using System.Text.Json;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.PromptEngine.Application;
using ContentFactory.PromptEngine.Domain;
using Dapper;

namespace ContentFactory.PromptEngine.Infrastructure;

internal sealed class DapperPromptLibrary(IDbConnectionFactory connections) : IPromptLibrary
{
    public async Task<PromptRecipe?> GetRecipeAsync(PromptContentType contentType, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<RecipeRow>(
            new CommandDefinition(
                "SELECT id AS Id, content_type AS ContentType, slots_json AS SlotsJson, version AS Version FROM prompt_recipes WHERE content_type = @ContentType ORDER BY version DESC LIMIT 1",
                new { ContentType = contentType.ToString() },
                cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        var slots = JsonSerializer.Deserialize<List<RecipeSlotJson>>(row.SlotsJson) ?? [];
        return new PromptRecipe(
            row.Id,
            Enum.Parse<PromptContentType>(row.ContentType),
            slots.Select(s => new PromptRecipeSlot(
                Enum.Parse<PromptSlot>(s.Slot),
                s.Required,
                s.BlockIds.Select(Guid.Parse).ToHashSet())).ToArray(),
            row.Version);
    }

    public async Task<IReadOnlyList<PromptBlock>> GetBlocksAsync(PromptContentType contentType, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<BlockRow>(
            new CommandDefinition(
                "SELECT id AS Id, slot AS Slot, content AS Content, content_types_json AS ContentTypesJson, version AS Version FROM prompt_blocks",
                cancellationToken: ct));

        var blocks = new List<PromptBlock>();
        foreach (var row in rows)
        {
            var types = JsonSerializer.Deserialize<List<string>>(row.ContentTypesJson)?
                .Select(v => Enum.Parse<PromptContentType>(v)).ToArray() ?? [];
            if (types.Contains(contentType))
            {
                blocks.Add(PromptBlock.Rehydrate(
                    row.Id,
                    Enum.Parse<PromptSlot>(row.Slot),
                    row.Content,
                    types,
                    row.Version));
            }
        }

        return blocks;
    }

    public async Task<IReadOnlyList<VariationAxis>> GetAxesAsync(PromptContentType contentType, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<AxisRow>(
            new CommandDefinition(
                "SELECT id AS Id, name AS Name, applies_to_json AS AppliesToJson, values_json AS ValuesJson FROM variation_axes",
                cancellationToken: ct));

        var axes = new List<VariationAxis>();
        foreach (var row in rows)
        {
            var types = JsonSerializer.Deserialize<List<string>>(row.AppliesToJson)?
                .Select(v => Enum.Parse<PromptContentType>(v)).ToArray() ?? [];
            if (!types.Contains(contentType))
            {
                continue;
            }

            var values = JsonSerializer.Deserialize<List<VariationValueJson>>(row.ValuesJson)?
                .Select(v => new VariationValue(v.Text, v.Weight)).ToArray() ?? [];
            axes.Add(new VariationAxis(row.Id, row.Name, values));
        }

        return axes;
    }

    private sealed record RecipeRow(Guid Id, string ContentType, string SlotsJson, int Version);
    private sealed record RecipeSlotJson(string Slot, bool Required, List<string> BlockIds);
    private sealed record BlockRow(Guid Id, string Slot, string Content, string ContentTypesJson, int Version);
    private sealed record AxisRow(Guid Id, string Name, string AppliesToJson, string ValuesJson);
    private sealed record VariationValueJson(string Text, int Weight);
}
