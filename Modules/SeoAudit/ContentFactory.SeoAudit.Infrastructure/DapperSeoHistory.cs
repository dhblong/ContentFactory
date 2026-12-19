using System.Data.Common;
using System.Text;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.SeoAudit.Application;
using Dapper;

namespace ContentFactory.SeoAudit.Infrastructure;

internal sealed class DapperSeoHistory(IDbConnectionFactory connections, TimeProvider clock) : ISeoHistory
{
    private const int AuditBatch = 500;
    private const int CheckBatch = 1000;

    public async Task<IReadOnlyDictionary<string, string>> LoadKeywordsAsync(string host, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<KeywordRow>(new CommandDefinition(
            "SELECT url_hash AS UrlHash, keyword AS Keyword FROM seo_focus_keywords WHERE host = @host", new { host }, cancellationToken: ct));
        return rows.ToDictionary(r => r.UrlHash, r => r.Keyword, StringComparer.Ordinal);
    }

    public async Task SetKeywordAsync(string host, string urlHash, string? keyword, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        if (string.IsNullOrWhiteSpace(keyword))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM seo_focus_keywords WHERE host = @host AND url_hash = @urlHash", new { host, urlHash }, cancellationToken: ct));
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO seo_focus_keywords (host, url_hash, keyword, updated_at) VALUES (@host, @urlHash, @Keyword, @Now)
            ON DUPLICATE KEY UPDATE keyword = VALUES(keyword), updated_at = VALUES(updated_at)
            """,
            new { host, urlHash, Keyword = Cut(keyword.Trim(), SeoReport.KeywordMaxLength), Now = clock.GetUtcNow().UtcDateTime },
            cancellationToken: ct));
    }

    public async Task SaveAsync(string sourceType, Guid sourceId, IReadOnlyList<PageAudit> audits, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var unique = audits.DistinctBy(a => a.UrlHash).ToList();
        foreach (var batch in unique.Chunk(AuditBatch))
        {
            await InsertAuditsAsync(connection, transaction, sourceType, sourceId, batch, ct);
        }

        // Read the ids back rather than trusting auto-increment to be consecutive.
        var ids = (await connection.QueryAsync<IdRow>(new CommandDefinition(
                "SELECT id AS Id, url_hash AS UrlHash FROM seo_audits WHERE source_id = @sourceId", new { sourceId }, transaction, cancellationToken: ct)))
            .ToDictionary(r => r.UrlHash, r => r.Id, StringComparer.Ordinal);
        await InsertChecksAsync(connection, transaction, unique.SelectMany(a => a.Report.Checks.Select(c => (Id: ids[a.UrlHash], Check: c))), ct);
        await WriteSummaryAsync(connection, transaction, sourceType, sourceId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task ReplaceAsync(string sourceType, Guid sourceId, PageAudit audit, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM seo_audits WHERE source_id = @sourceId AND url_hash = @UrlHash", new { sourceId, audit.UrlHash }, transaction, cancellationToken: ct));
        await InsertAuditsAsync(connection, transaction, sourceType, sourceId, [audit], ct);
        var id = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT id FROM seo_audits WHERE source_id = @sourceId AND url_hash = @UrlHash", new { sourceId, audit.UrlHash }, transaction, cancellationToken: ct));
        await InsertChecksAsync(connection, transaction, audit.Report.Checks.Select(c => (id, c)), ct);
        await WriteSummaryAsync(connection, transaction, sourceType, sourceId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<PageAudit>> LoadAsync(Guid sourceId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var checks = (await connection.QueryAsync<CheckRow>(new CommandDefinition(
                """
                SELECT c.audit_id AS AuditId, c.rule_code AS Code, c.result AS Result, c.detail AS Detail
                FROM seo_audit_checks c JOIN seo_audits a ON a.id = c.audit_id WHERE a.source_id = @sourceId
                """,
                new { sourceId },
                cancellationToken: ct)))
            .ToLookup(c => c.AuditId);
        var audits = await connection.QueryAsync<AuditRow>(new CommandDefinition(
            """
            SELECT id AS Id, url AS Url, url_hash AS UrlHash, focus_keyword AS Keyword, keyword_is_guess AS KeywordIsGuess,
                   score AS Score, rules_version AS RulesVersion
            FROM seo_audits WHERE source_id = @sourceId ORDER BY id
            """,
            new { sourceId },
            cancellationToken: ct));

        return [.. audits.Select(a => new PageAudit(a.Url, a.UrlHash, new SeoReport(a.Keyword, a.KeywordIsGuess, a.Score, a.RulesVersion,
            [.. checks[a.Id].OrderBy(c => Order(c.Code)).Select(c => SeoCheckCatalog.Describe(c.Code, Enum.Parse<SeoCheckResult>(c.Result), c.Detail ?? string.Empty))])))];
    }

    public async Task<IReadOnlyDictionary<Guid, SeoSummary>> LoadSummariesAsync(IReadOnlyCollection<Guid> sourceIds, CancellationToken ct)
    {
        if (sourceIds.Count == 0)
        {
            return new Dictionary<Guid, SeoSummary>();
        }

        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<SummaryRow>(new CommandDefinition(
            """
            SELECT source_id AS SourceId, avg_score AS AvgScore, good_count AS Good, ok_count AS Ok, bad_count AS Bad, rules_version AS RulesVersion
            FROM seo_source_summaries WHERE source_id IN @sourceIds
            """,
            new { sourceIds },
            cancellationToken: ct));
        return rows.ToDictionary(r => r.SourceId, r => new SeoSummary(r.AvgScore, r.Good, r.Ok, r.Bad, r.RulesVersion));
    }

    public async Task DeleteAsync(Guid sourceId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM seo_audits WHERE source_id = @sourceId", new { sourceId }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM seo_source_summaries WHERE source_id = @sourceId", new { sourceId }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    private async Task InsertAuditsAsync(
        DbConnection connection, DbTransaction transaction, string sourceType, Guid sourceId, IReadOnlyList<PageAudit> batch, CancellationToken ct)
    {
        var sql = new StringBuilder(
            "INSERT INTO seo_audits (source_type, source_id, url, url_hash, focus_keyword, keyword_is_guess, score, rules_version, audited_at) VALUES ");
        var parameters = new DynamicParameters(new { sourceType, sourceId, Now = clock.GetUtcNow().UtcDateTime });
        for (var i = 0; i < batch.Count; i++)
        {
            var audit = batch[i];
            sql.Append(i == 0 ? string.Empty : ", ").Append($"(@sourceType, @sourceId, @Url{i}, @Hash{i}, @Keyword{i}, @Guess{i}, @Score{i}, @Rules{i}, @Now)");
            parameters.Add($"Url{i}", Cut(audit.Url, 2048));
            parameters.Add($"Hash{i}", audit.UrlHash);
            parameters.Add($"Keyword{i}", Cut(audit.Report.Keyword, SeoReport.KeywordMaxLength));
            parameters.Add($"Guess{i}", audit.Report.KeywordIsGuess);
            parameters.Add($"Score{i}", Math.Clamp(audit.Report.Score, 0, 100));
            parameters.Add($"Rules{i}", audit.Report.RulesVersion);
        }

        await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
    }

    private static async Task InsertChecksAsync(
        DbConnection connection, DbTransaction transaction, IEnumerable<(long Id, SeoCheck Check)> checks, CancellationToken ct)
    {
        foreach (var batch in checks.DistinctBy(c => (c.Id, c.Check.Code)).Chunk(CheckBatch))
        {
            var sql = new StringBuilder("INSERT INTO seo_audit_checks (audit_id, rule_code, result, detail) VALUES ");
            var parameters = new DynamicParameters();
            for (var i = 0; i < batch.Length; i++)
            {
                sql.Append(i == 0 ? string.Empty : ", ").Append($"(@Id{i}, @Code{i}, @Result{i}, @Detail{i})");
                parameters.Add($"Id{i}", batch[i].Id);
                parameters.Add($"Code{i}", Cut(batch[i].Check.Code, 50));
                parameters.Add($"Result{i}", batch[i].Check.Result.ToString());
                parameters.Add($"Detail{i}", Cut(batch[i].Check.Detail, 500));
            }

            await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
        }
    }

    private static async Task WriteSummaryAsync(DbConnection connection, DbTransaction transaction, string sourceType, Guid sourceId, CancellationToken ct)
    {
        var scores = (await connection.QueryAsync<ScoreRow>(new CommandDefinition(
            "SELECT score AS Score, rules_version AS RulesVersion FROM seo_audits WHERE source_id = @sourceId", new { sourceId }, transaction, cancellationToken: ct)))
            .Select(s => (s.Score, s.RulesVersion)).ToList();
        var summary = SeoSummary.From(scores);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO seo_source_summaries (source_id, source_type, avg_score, good_count, ok_count, bad_count, rules_version)
            VALUES (@sourceId, @sourceType, @AvgScore, @Good, @Ok, @Bad, @RulesVersion)
            ON DUPLICATE KEY UPDATE avg_score = VALUES(avg_score), good_count = VALUES(good_count), ok_count = VALUES(ok_count),
                bad_count = VALUES(bad_count), rules_version = VALUES(rules_version)
            """,
            new { sourceId, sourceType, summary.AvgScore, summary.Good, summary.Ok, summary.Bad, summary.RulesVersion },
            transaction,
            cancellationToken: ct));
    }

    private static int Order(string code)
    {
        var index = ContentFactory.SeoAudit.Domain.SeoRules.All.ToList().FindIndex(r => r.Code == code);
        return index < 0 ? int.MaxValue : index;
    }

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    private sealed class KeywordRow
    {
        public string UrlHash { get; set; } = string.Empty;
        public string Keyword { get; set; } = string.Empty;
    }

    private sealed class IdRow
    {
        public long Id { get; set; }
        public string UrlHash { get; set; } = string.Empty;
    }

    private sealed class CheckRow
    {
        public long AuditId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Result { get; set; } = string.Empty;
        public string? Detail { get; set; }
    }

    private sealed class AuditRow
    {
        public long Id { get; set; }
        public string Url { get; set; } = string.Empty;
        public string UrlHash { get; set; } = string.Empty;
        public string? Keyword { get; set; }
        public bool KeywordIsGuess { get; set; }
        public int Score { get; set; }
        public int RulesVersion { get; set; }
    }

    private sealed class ScoreRow
    {
        public int Score { get; set; }
        public int RulesVersion { get; set; }
    }

    private sealed class SummaryRow
    {
        public Guid SourceId { get; set; }
        public int AvgScore { get; set; }
        public int Good { get; set; }
        public int Ok { get; set; }
        public int Bad { get; set; }
        public int RulesVersion { get; set; }
    }
}
