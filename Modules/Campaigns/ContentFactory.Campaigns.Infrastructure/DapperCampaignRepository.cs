using System.Data.Common;
using System.Text;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;
using ContentFactory.Persistence.Abstractions;
using Dapper;

namespace ContentFactory.Campaigns.Infrastructure;

internal sealed class DapperCampaignRepository(IDbConnectionFactory connections) : ICampaignRepository
{
    private const int TopicBatchSize = 1000;

    private const string SelectColumns =
        "id AS Id, name AS Name, goal AS Goal, content_type AS ContentType, language AS Language, tone AS Tone, " +
        "variants_per_topic AS VariantsPerTopic, status AS Status, created_at AS CreatedAt, updated_at AS UpdatedAt, version AS Version";

    public async Task<Campaign?> GetAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<CampaignRow>(
            new CommandDefinition($"SELECT {SelectColumns} FROM campaigns WHERE id = @id", new { id }, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        var topics = await connection.QueryAsync<TopicRow>(new CommandDefinition(
            "SELECT id AS Id, text AS Text, position AS Position FROM campaign_topics WHERE campaign_id = @id ORDER BY position",
            new { id },
            cancellationToken: ct));

        return Campaign.Rehydrate(
            row.Id,
            new CampaignDetails(row.Name, row.Goal, Enum.Parse<ContentType>(row.ContentType), row.Language, row.Tone, row.VariantsPerTopic),
            Enum.Parse<CampaignStatus>(row.Status),
            topics.Select(t => new CampaignTopic(t.Id, t.Text, t.Position)),
            AsUtc(row.CreatedAt),
            AsUtc(row.UpdatedAt),
            row.Version);
    }

    public async Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<SummaryRow>(new CommandDefinition(
            """
            SELECT c.id AS Id, c.name AS Name, c.content_type AS ContentType, c.status AS Status,
                   (SELECT COUNT(*) FROM campaign_topics t WHERE t.campaign_id = c.id) AS TopicCount,
                   c.variants_per_topic AS VariantsPerTopic, c.updated_at AS UpdatedAt
            FROM campaigns c
            ORDER BY c.updated_at DESC
            """,
            cancellationToken: ct));

        return [.. rows.Select(r => new CampaignSummaryDto(
            r.Id,
            r.Name,
            Enum.Parse<ContentType>(r.ContentType).ToContract(),
            Enum.Parse<CampaignStatus>(r.Status).ToContract(),
            (int)r.TopicCount,
            r.VariantsPerTopic,
            AsUtc(r.UpdatedAt)))];
    }

    public async Task AddAsync(Campaign campaign, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO campaigns (id, name, goal, content_type, language, tone, variants_per_topic, status, created_at, updated_at, version)
            VALUES (@Id, @Name, @Goal, @ContentType, @Language, @Tone, @VariantsPerTopic, @Status, @CreatedAt, @UpdatedAt, @Version)
            """,
            ToParameters(campaign, campaign.Version),
            transaction,
            cancellationToken: ct));
        await InsertTopicsAsync(connection, transaction, campaign.Id, campaign.Topics, ct);

        await transaction.CommitAsync(ct);
    }

    public async Task<Result<int>> UpdateAsync(Campaign campaign, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        var nextVersion = campaign.Version + 1;
        var parameters = ToParameters(campaign, nextVersion);
        parameters.Add("ExpectedVersion", campaign.Version);
        var updated = await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE campaigns
            SET name = @Name, goal = @Goal, content_type = @ContentType, language = @Language, tone = @Tone,
                variants_per_topic = @VariantsPerTopic, status = @Status, updated_at = @UpdatedAt, version = @Version
            WHERE id = @Id AND version = @ExpectedVersion
            """,
            parameters,
            transaction,
            cancellationToken: ct));

        if (updated == 0)
        {
            await transaction.RollbackAsync(ct);
            return Result.Failure<int>(CampaignErrors.ConcurrencyConflict);
        }

        await SyncTopicsAsync(connection, transaction, campaign, ct);

        await transaction.CommitAsync(ct);
        return Result.Success(nextVersion);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return 0 < await connection.ExecuteAsync(new CommandDefinition("DELETE FROM campaigns WHERE id = @id AND status IN ('Draft', 'Cancelled')", new { id }, cancellationToken: ct));
    }

    // Writes only the difference so untouched topic rows (and anything referencing them later) stay in place.
    private static async Task SyncTopicsAsync(DbConnection connection, DbTransaction transaction, Campaign campaign, CancellationToken ct)
    {
        var stored = (await connection.QueryAsync<StoredTopicRow>(new CommandDefinition(
            "SELECT id AS Id, position AS Position FROM campaign_topics WHERE campaign_id = @Id",
            new { campaign.Id },
            transaction,
            cancellationToken: ct))).ToDictionary(t => t.Id, t => t.Position);
        var current = campaign.Topics.ToDictionary(t => t.Id);

        foreach (var batch in stored.Keys.Where(id => !current.ContainsKey(id)).Chunk(TopicBatchSize))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM campaign_topics WHERE id IN @Ids", new { Ids = batch }, transaction, cancellationToken: ct));
        }

        foreach (var batch in campaign.Topics.Where(t => stored.TryGetValue(t.Id, out var position) && position != t.Position).Chunk(TopicBatchSize))
        {
            var sql = new StringBuilder("UPDATE campaign_topics SET position = CASE id");
            var parameters = new DynamicParameters();
            for (var i = 0; i < batch.Length; i++)
            {
                sql.Append($" WHEN @Id{i} THEN @Position{i}");
                parameters.Add($"Id{i}", batch[i].Id);
                parameters.Add($"Position{i}", batch[i].Position);
            }

            sql.Append(" END WHERE id IN @Ids");
            parameters.Add("Ids", batch.Select(t => t.Id).ToArray());
            await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
        }

        await InsertTopicsAsync(connection, transaction, campaign.Id, [.. campaign.Topics.Where(t => !stored.ContainsKey(t.Id))], ct);
    }

    private static async Task InsertTopicsAsync(DbConnection connection, DbTransaction transaction, Guid campaignId, IReadOnlyList<CampaignTopic> topics, CancellationToken ct)
    {
        foreach (var batch in topics.Chunk(TopicBatchSize))
        {
            var sql = new StringBuilder("INSERT INTO campaign_topics (id, campaign_id, text, position) VALUES ");
            var parameters = new DynamicParameters();
            parameters.Add("CampaignId", campaignId);
            for (var i = 0; i < batch.Length; i++)
            {
                sql.Append(i == 0 ? string.Empty : ", ").Append($"(@Id{i}, @CampaignId, @Text{i}, @Position{i})");
                parameters.Add($"Id{i}", batch[i].Id);
                parameters.Add($"Text{i}", batch[i].Text);
                parameters.Add($"Position{i}", batch[i].Position);
            }

            await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
        }
    }

    private static DynamicParameters ToParameters(Campaign campaign, int version) => new(new
    {
        campaign.Id,
        campaign.Name,
        campaign.Goal,
        ContentType = campaign.ContentType.ToString(),
        campaign.Language,
        campaign.Tone,
        campaign.VariantsPerTopic,
        Status = campaign.Status.ToString(),
        CreatedAt = campaign.CreatedAt.UtcDateTime,
        UpdatedAt = campaign.UpdatedAt.UtcDateTime,
        Version = version,
    });

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record CampaignRow(
        Guid Id, string Name, string? Goal, string ContentType, string Language, string? Tone,
        int VariantsPerTopic, string Status, DateTime CreatedAt, DateTime UpdatedAt, int Version);

    private sealed record TopicRow(Guid Id, string Text, int Position);

    private sealed record StoredTopicRow(Guid Id, int Position);

    private sealed record SummaryRow(
        Guid Id, string Name, string ContentType, string Status, long TopicCount, int VariantsPerTopic, DateTime UpdatedAt);
}
