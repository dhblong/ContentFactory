using System.Text.Json;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Persistence.Abstractions;
using Dapper;

namespace ContentFactory.BusinessFacts.Infrastructure;

internal sealed class DapperBusinessFactRepository(IDbConnectionFactory connections) : IBusinessFactRepository
{
    public async Task<IReadOnlyList<BusinessProfileDto>> ListAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<ProfileRow>(new CommandDefinition(
            """
            SELECT p.id AS Id, p.name AS Name, p.info_json AS InfoJson,
                   (SELECT COUNT(*) FROM business_facts f WHERE f.profile_id = p.id) AS FactCount
            FROM business_profiles p ORDER BY p.name
            """,
            cancellationToken: ct));
        return [.. rows.Select(r => new BusinessProfileDto(r.Id, r.Name, JsonSerializer.Deserialize<BusinessInfo>(r.InfoJson) ?? BusinessInfo.Empty, (int)r.FactCount))];
    }

    public Task AddAsync(Guid id, string name, DateTime now, CancellationToken ct) => ExecuteAsync(
        "INSERT INTO business_profiles (id, name, info_json, created_at, updated_at) VALUES (@id, @name, @info, @now, @now)",
        new { id, name, info = JsonSerializer.Serialize(BusinessInfo.Empty), now },
        ct);

    public Task<bool> RenameAsync(Guid id, string name, DateTime now, CancellationToken ct) =>
        ExecuteAsync("UPDATE business_profiles SET name = @name, updated_at = @now WHERE id = @id", new { id, name, now }, ct);

    public Task<bool> SaveInfoAsync(Guid id, BusinessInfo info, DateTime now, CancellationToken ct) => ExecuteAsync(
        "UPDATE business_profiles SET info_json = @info, updated_at = @now WHERE id = @id",
        new { id, info = JsonSerializer.Serialize(info), now },
        ct);

    public Task DeleteAsync(Guid id, CancellationToken ct) => ExecuteAsync("DELETE FROM business_profiles WHERE id = @id", new { id }, ct);

    public async Task<IReadOnlyList<FactDto>> ListFactsAsync(Guid profileId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<FactRow>(new CommandDefinition(
            """
            SELECT id AS Id, kind AS Kind, name AS Name, content AS Content, used_for AS UsedFor, link AS Link, review_before AS ReviewBefore, active AS Active
            FROM business_facts WHERE profile_id = @profileId ORDER BY position, id
            """,
            new { profileId },
            cancellationToken: ct));
        return [.. rows.Select(r => new FactDto(r.Id, new FactInput(
            Enum.Parse<FactKind>(r.Kind), r.Name, r.Content, r.UsedFor, r.Link, r.ReviewBefore is { } date ? DateOnly.FromDateTime(date) : null, r.Active)))];
    }

    public Task AddFactAsync(Guid profileId, FactDto fact, DateTime now, CancellationToken ct) => ExecuteAsync(
        """
        INSERT INTO business_facts (id, profile_id, position, kind, name, content, used_for, link, review_before, active, created_at, updated_at)
        SELECT @Id, @ProfileId, COALESCE(MAX(position), 0) + 1, @Kind, @Name, @Content, @UsedFor, @Link, @ReviewBefore, @Active, @Now, @Now
        FROM business_facts WHERE profile_id = @ProfileId
        """,
        Parameters(profileId, fact, now),
        ct);

    public Task<bool> UpdateFactAsync(FactDto fact, DateTime now, CancellationToken ct) => ExecuteAsync(
        """
        UPDATE business_facts SET kind = @Kind, name = @Name, content = @Content, used_for = @UsedFor, link = @Link,
               review_before = @ReviewBefore, active = @Active, updated_at = @Now
        WHERE id = @Id
        """,
        Parameters(null, fact, now),
        ct);

    public Task DeleteFactAsync(Guid id, CancellationToken ct) => ExecuteAsync("DELETE FROM business_facts WHERE id = @id", new { id }, ct);

    private static object Parameters(Guid? profileId, FactDto fact, DateTime now) => new
    {
        fact.Id,
        ProfileId = profileId,
        Kind = fact.Data.Kind.ToString(),
        fact.Data.Name,
        fact.Data.Content,
        fact.Data.UsedFor,
        fact.Data.Link,
        ReviewBefore = fact.Data.ReviewBefore?.ToDateTime(TimeOnly.MinValue),
        fact.Data.Active,
        Now = now,
    };

    private async Task<bool> ExecuteAsync(string sql, object parameters, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: ct)) > 0;
    }

    // Lớp có setter: Dapper tự đổi kiểu cột (BOOLEAN, BIGINT, DATE) sang kiểu thuộc tính.
    private sealed class ProfileRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";

        public string InfoJson { get; set; } = "";

        public long FactCount { get; set; }
    }

    private sealed class FactRow
    {
        public Guid Id { get; set; }

        public string Kind { get; set; } = "";

        public string Name { get; set; } = "";

        public string Content { get; set; } = "";

        public string UsedFor { get; set; } = "";

        public string? Link { get; set; }

        public DateTime? ReviewBefore { get; set; }

        public bool Active { get; set; }
    }
}
