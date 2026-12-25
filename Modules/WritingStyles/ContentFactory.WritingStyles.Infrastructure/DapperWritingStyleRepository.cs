using System.Text.Json;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.WritingStyles.Application;
using Dapper;

namespace ContentFactory.WritingStyles.Infrastructure;

internal sealed class DapperWritingStyleRepository(IDbConnectionFactory connections) : IWritingStyleRepository
{
    public async Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<StyleRow>(new CommandDefinition(
            """
            SELECT s.id AS Id, s.name AS Name, s.guide_json AS GuideJson,
                   (SELECT COUNT(*) FROM writing_samples w WHERE w.style_id = s.id) AS SampleCount
            FROM writing_styles s ORDER BY s.name
            """,
            cancellationToken: ct));
        return [.. rows.Select(r => new WritingStyleDto(r.Id, r.Name, JsonSerializer.Deserialize<StyleGuide>(r.GuideJson) ?? StyleGuide.Empty, (int)r.SampleCount))];
    }

    public Task AddAsync(Guid id, string name, DateTime now, CancellationToken ct) => ExecuteAsync(
        "INSERT INTO writing_styles (id, name, guide_json, created_at, updated_at) VALUES (@id, @name, @guide, @now, @now)",
        new { id, name, guide = JsonSerializer.Serialize(StyleGuide.Empty), now },
        ct);

    public Task<bool> RenameAsync(Guid id, string name, DateTime now, CancellationToken ct) =>
        ExecuteAsync("UPDATE writing_styles SET name = @name, updated_at = @now WHERE id = @id", new { id, name, now }, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct) => ExecuteAsync("DELETE FROM writing_styles WHERE id = @id", new { id }, ct);

    public Task<bool> SaveGuideAsync(Guid id, StyleGuide guide, DateTime now, CancellationToken ct) => ExecuteAsync(
        "UPDATE writing_styles SET guide_json = @guide, updated_at = @now WHERE id = @id",
        new { id, guide = JsonSerializer.Serialize(guide), now },
        ct);

    public async Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<SampleRow>(new CommandDefinition(
            """
            SELECT id AS Id, title AS Title, content AS Content, source AS Source, included AS Included, word_count AS WordCount
            FROM writing_samples WHERE style_id = @styleId ORDER BY created_at, id
            """,
            new { styleId },
            cancellationToken: ct));
        return [.. rows.Select(r => new SampleDto(r.Id, r.Title, r.Content, r.Source, r.Included, r.WordCount))];
    }

    public Task AddSampleAsync(Guid styleId, SampleDto sample, DateTime now, CancellationToken ct) => ExecuteAsync(
        """
        INSERT INTO writing_samples (id, style_id, title, content, source, included, word_count, created_at, updated_at)
        VALUES (@Id, @styleId, @Title, @Content, @Source, @Included, @WordCount, @now, @now)
        """,
        new { sample.Id, styleId, sample.Title, sample.Content, sample.Source, sample.Included, sample.WordCount, now },
        ct);

    public Task<bool> UpdateSampleAsync(Guid id, SampleInput input, int wordCount, DateTime now, CancellationToken ct) => ExecuteAsync(
        "UPDATE writing_samples SET title = @Title, content = @Content, source = @Source, word_count = @wordCount, updated_at = @now WHERE id = @id",
        new { id, input.Title, input.Content, input.Source, wordCount, now },
        ct);

    public Task<bool> SetIncludedAsync(Guid id, bool included, CancellationToken ct) =>
        ExecuteAsync("UPDATE writing_samples SET included = @included WHERE id = @id", new { id, included }, ct);

    public Task DeleteSampleAsync(Guid id, CancellationToken ct) => ExecuteAsync("DELETE FROM writing_samples WHERE id = @id", new { id }, ct);

    private async Task<bool> ExecuteAsync(string sql, object parameters, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: ct)) > 0;
    }

    // Lớp có setter: Dapper tự đổi kiểu cột (BOOLEAN, INT, BIGINT) sang kiểu thuộc tính.
    private sealed class StyleRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";

        public string GuideJson { get; set; } = "";

        public long SampleCount { get; set; }
    }

    private sealed class SampleRow
    {
        public Guid Id { get; set; }

        public string Title { get; set; } = "";

        public string Content { get; set; } = "";

        public string? Source { get; set; }

        public bool Included { get; set; }

        public int WordCount { get; set; }
    }
}
