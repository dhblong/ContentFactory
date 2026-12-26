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

    public async Task<IReadOnlyList<PromptBlock>> ListBlocksAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<BlockRow>(new CommandDefinition(
            "SELECT id AS Id, slot AS Slot, content AS Content, custom_content AS CustomContent, content_types_json AS ContentTypesJson FROM prompt_blocks ORDER BY id",
            cancellationToken: ct));
        return
        [
            .. rows.Select(r => new PromptBlock(
                r.Id, Enum.Parse<PromptSlot>(r.Slot), r.Content.ReplaceLineEndings("\n"), Types(r.ContentTypesJson), r.CustomContent?.ReplaceLineEndings("\n"))),
        ];
    }

    public async Task<IReadOnlyList<VariationAxis>> ListAxesAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<AxisRow>(new CommandDefinition(
            "SELECT id AS Id, name AS Name, applies_to_json AS AppliesToJson, values_json AS ValuesJson, custom_values_json AS CustomValuesJson FROM variation_axes ORDER BY id",
            cancellationToken: ct));
        return
        [
            .. rows.Select(r => new VariationAxis(
                r.Id, r.Name, Strings(r.ValuesJson), Types(r.AppliesToJson), r.CustomValuesJson is null ? null : Strings(r.CustomValuesJson))),
        ];
    }

    public Task SaveBlockAsync(Guid id, string? content, CancellationToken ct) =>
        ExecuteAsync("UPDATE prompt_blocks SET custom_content = @value, updated_at = UTC_TIMESTAMP(6) WHERE id = @id", id, content, ct);

    public Task SaveAxisAsync(Guid id, IReadOnlyList<string>? values, CancellationToken ct) =>
        ExecuteAsync(
            "UPDATE variation_axes SET custom_values_json = @value, updated_at = UTC_TIMESTAMP(6) WHERE id = @id",
            id, values is null ? null : JsonSerializer.Serialize(values), ct);

    private async Task ExecuteAsync(string sql, Guid id, string? value, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(sql, new { id, value }, cancellationToken: ct));
    }

    private static List<string> Strings(string json) => JsonSerializer.Deserialize<List<string>>(json) ?? [];

    private static HashSet<PromptContentType> Types(string json) => [.. Strings(json).Select(Enum.Parse<PromptContentType>)];

    private sealed record RecipeRow(Guid Id, string ContentType, string SlotsJson, int Version);
    private sealed record RecipeSlotJson(string Slot, bool Required, List<string> BlockIds);
    private sealed record BlockRow(Guid Id, string Slot, string Content, string? CustomContent, string ContentTypesJson);
    private sealed record AxisRow(Guid Id, string Name, string AppliesToJson, string ValuesJson, string? CustomValuesJson);
}
