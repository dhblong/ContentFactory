using System.Data.Common;
using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;
using ContentFactory.Persistence.Abstractions;
using Dapper;

namespace ContentFactory.Keywords.Infrastructure;

internal sealed class DapperKeywordRepository(IDbConnectionFactory connections) : IKeywordRepository
{
    private const int BatchSize = 1000;

    public async Task<IReadOnlyList<KeywordDto>> ListAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<KeywordRow>(new CommandDefinition(
            """
            SELECT k.id AS Id, k.text AS Text, k.avg_monthly_searches AS AvgMonthlySearches, k.competition AS Competition,
                   k.competition_index AS CompetitionIndex, k.low_bid_micros AS LowBidMicros, k.high_bid_micros AS HighBidMicros,
                   k.source AS Source, k.metrics_updated_at AS MetricsUpdatedAt,
                   (SELECT COUNT(*) FROM keyword_lsi l WHERE l.keyword_id = k.id) AS LsiCount
            FROM keywords k
            ORDER BY k.id
            """,
            cancellationToken: ct));
        var members = await connection.QueryAsync<MemberRow>(new CommandDefinition(
            "SELECT keyword_id AS KeywordId, group_id AS GroupId FROM keyword_group_members ORDER BY group_id",
            cancellationToken: ct));
        var groupsByKeyword = members.GroupBy(m => m.KeywordId).ToDictionary(g => g.Key, g => (IReadOnlyList<int>)[.. g.Select(m => m.GroupId)]);

        return [.. rows.Select(r => new KeywordDto(
            r.Id,
            r.Text,
            new KeywordMetrics(r.AvgMonthlySearches, ParseCompetition(r.Competition), r.CompetitionIndex, r.LowBidMicros, r.HighBidMicros),
            Enum.Parse<KeywordSource>(r.Source),
            r.MetricsUpdatedAt is { } updated ? DateTime.SpecifyKind(updated, DateTimeKind.Utc) : null,
            (int)r.LsiCount,
            groupsByKeyword.TryGetValue(r.Id, out var groups) ? groups : []))];
    }

    public async Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return await ExistingKeysAsync(connection, null, keys, ct);
    }

    public async Task<IReadOnlyList<long>> AddAsync(IReadOnlyList<NewKeyword> keywords, string? groupName, DateTime now, CancellationToken ct)
    {
        var fresh = new List<(string Text, string Key, NewKeyword Source)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var keyword in keywords)
        {
            var text = KeywordText.Clean(keyword.Text);
            if (KeywordText.IsValid(text) && seen.Add(KeywordText.Key(text)))
            {
                fresh.Add((text, KeywordText.Key(text), keyword));
            }
        }

        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var existing = await ExistingKeysAsync(connection, transaction, [.. fresh.Select(f => f.Key)], ct);
        var toInsert = fresh.Where(f => !existing.Contains(f.Key)).ToList();
        var ids = new List<long>(toInsert.Count);
        foreach (var batch in toInsert.Chunk(BatchSize))
        {
            var parameters = new DynamicParameters();
            var values = new List<string>(batch.Length);
            for (var i = 0; i < batch.Length; i++)
            {
                var (text, key, source) = batch[i];
                values.Add($"(@t{i}, @k{i}, @a{i}, @c{i}, @ci{i}, @lo{i}, @hi{i}, @s{i}, @mu{i}, @now)");
                parameters.Add($"t{i}", text);
                parameters.Add($"k{i}", key);
                parameters.Add($"a{i}", source.Metrics.AvgMonthlySearches);
                parameters.Add($"c{i}", FormatCompetition(source.Metrics.Competition));
                parameters.Add($"ci{i}", source.Metrics.CompetitionIndex);
                parameters.Add($"lo{i}", source.Metrics.LowBidMicros);
                parameters.Add($"hi{i}", source.Metrics.HighBidMicros);
                parameters.Add($"s{i}", source.Source.ToString());
                parameters.Add($"mu{i}", HasMetrics(source.Metrics) ? now : null);
            }

            parameters.Add("now", now);
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT IGNORE INTO keywords (text, text_key, avg_monthly_searches, competition, competition_index, " +
                "low_bid_micros, high_bid_micros, source, metrics_updated_at, created_at) VALUES " + string.Join(", ", values),
                parameters,
                transaction,
                cancellationToken: ct));

            var inserted = (await connection.QueryAsync<KeyIdRow>(new CommandDefinition(
                "SELECT id AS Id, text_key AS TextKey FROM keywords WHERE text_key IN @keys",
                new { keys = batch.Select(b => b.Key).ToArray() },
                transaction,
                cancellationToken: ct))).ToDictionary(r => r.TextKey, r => r.Id, StringComparer.Ordinal);
            ids.AddRange(batch.Where(b => inserted.ContainsKey(b.Key)).Select(b => inserted[b.Key]));
        }

        // Nhóm tạo trong cùng giao dịch: lưu lỗi thì không để lại nhóm rỗng; không có từ mới thì không tạo nhóm.
        if (groupName is not null && ids.Count > 0)
        {
            var cleaned = KeywordText.Clean(groupName);
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT IGNORE INTO keyword_groups (name) VALUES (@cleaned)", new { cleaned }, transaction, cancellationToken: ct));
            var group = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT id FROM keyword_groups WHERE name = @cleaned", new { cleaned }, transaction, cancellationToken: ct));
            await AssignAsync(connection, transaction, ids, group, ct);
        }

        await transaction.CommitAsync(ct);
        return ids;
    }

    public async Task UpdateMetricsAsync(IReadOnlyList<(long Id, KeywordMetrics Metrics)> rows, DateTime now, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            UPDATE keywords SET avg_monthly_searches = @Avg, competition = @Competition, competition_index = @Index,
                   low_bid_micros = @Low, high_bid_micros = @High, metrics_updated_at = @Now
            WHERE id = @Id
            """,
            rows.Select(r => new
            {
                r.Id,
                Avg = r.Metrics.AvgMonthlySearches,
                Competition = FormatCompetition(r.Metrics.Competition),
                Index = r.Metrics.CompetitionIndex,
                Low = r.Metrics.LowBidMicros,
                High = r.Metrics.HighBidMicros,
                Now = now,
            }),
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    public async Task<int> DeleteAsync(IReadOnlyList<long> ids, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var removedLsi = 0;
        foreach (var batch in ids.Chunk(BatchSize))
        {
            removedLsi += await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM keyword_lsi WHERE keyword_id IN @batch", new { batch }, transaction, cancellationToken: ct));
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM keywords WHERE id IN @batch", new { batch }, transaction, cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
        return removedLsi;
    }

    public async Task<IReadOnlyList<KeywordGroupDto>> ListGroupsAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<GroupRow>(new CommandDefinition(
            "SELECT id AS Id, name AS Name FROM keyword_groups ORDER BY name", cancellationToken: ct));
        return [.. rows.Select(r => new KeywordGroupDto(r.Id, r.Name))];
    }

    public async Task<int> GetOrCreateGroupAsync(string name, CancellationToken ct)
    {
        var cleaned = KeywordText.Clean(name);
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT IGNORE INTO keyword_groups (name) VALUES (@cleaned)", new { cleaned }, cancellationToken: ct));
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT id FROM keyword_groups WHERE name = @cleaned", new { cleaned }, cancellationToken: ct));
    }

    public async Task RenameGroupAsync(int id, string name, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE keyword_groups SET name = @name WHERE id = @id", new { id, name = KeywordText.Clean(name) }, cancellationToken: ct));
    }

    public async Task DeleteGroupAsync(int id, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM keyword_groups WHERE id = @id", new { id }, cancellationToken: ct));
    }

    public async Task AssignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await AssignAsync(connection, transaction, ids, groupId, ct);
        await transaction.CommitAsync(ct);
    }

    public async Task UnassignAsync(IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        foreach (var batch in ids.Chunk(BatchSize))
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM keyword_group_members WHERE group_id = @groupId AND keyword_id IN @batch",
                new { groupId, batch },
                cancellationToken: ct));
        }
    }

    public async Task<IReadOnlyList<LsiDto>> ListLsiAsync(long keywordId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<LsiRow>(new CommandDefinition(
            """
            SELECT id AS Id, text AS Text, avg_monthly_searches AS AvgMonthlySearches, source AS Source
            FROM keyword_lsi WHERE keyword_id = @keywordId ORDER BY id
            """,
            new { keywordId },
            cancellationToken: ct));
        return [.. rows.Select(r => new LsiDto(r.Id, r.Text, r.AvgMonthlySearches, Enum.Parse<LsiSource>(r.Source)))];
    }

    public async Task AddLsiAsync(long keywordId, IReadOnlyList<NewLsi> items, DateTime now, CancellationToken ct)
    {
        var rows = items
            .Select(i => (Item: i, Text: KeywordText.Clean(i.Text)))
            .Where(r => KeywordText.IsValid(r.Text))
            .Select(r => new
            {
                KeywordId = keywordId,
                r.Text,
                Key = KeywordText.Key(r.Text),
                Avg = r.Item.AvgMonthlySearches,
                Source = r.Item.Source.ToString(),
                Now = now,
            })
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT IGNORE INTO keyword_lsi (keyword_id, text, text_key, avg_monthly_searches, source, created_at)
            VALUES (@KeywordId, @Text, @Key, @Avg, @Source, @Now)
            """,
            rows,
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    public async Task DeleteLsiAsync(long lsiId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM keyword_lsi WHERE id = @lsiId", new { lsiId }, cancellationToken: ct));
    }

    public async Task UpdateLsiMetricsAsync(IReadOnlyList<(long LsiId, long? AvgMonthlySearches)> rows, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE keyword_lsi SET avg_monthly_searches = @Avg WHERE id = @Id",
            rows.Select(r => new { Id = r.LsiId, Avg = r.AvgMonthlySearches }),
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<(long LsiId, long KeywordId, string Text)>> ListLsiForAsync(IReadOnlyList<long> keywordIds, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var result = new List<(long, long, string)>();
        foreach (var batch in keywordIds.Chunk(BatchSize))
        {
            var rows = await connection.QueryAsync<LsiOwnerRow>(new CommandDefinition(
                "SELECT id AS Id, keyword_id AS KeywordId, text AS Text FROM keyword_lsi WHERE keyword_id IN @batch ORDER BY id",
                new { batch },
                cancellationToken: ct));
            result.AddRange(rows.Select(r => (r.Id, r.KeywordId, r.Text)));
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> LsiByKeywordKeyAsync(CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<KeyTextRow>(new CommandDefinition(
            "SELECT k.text_key AS TextKey, l.text AS Text FROM keyword_lsi l JOIN keywords k ON k.id = l.keyword_id ORDER BY l.id",
            cancellationToken: ct));
        return rows
            .GroupBy(r => r.TextKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.Select(r => r.Text)], StringComparer.Ordinal);
    }

    private static async Task<IReadOnlySet<string>> ExistingKeysAsync(
        DbConnection connection, DbTransaction? transaction, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var batch in keys.Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            var rows = await connection.QueryAsync<string>(new CommandDefinition(
                "SELECT text_key FROM keywords WHERE text_key IN @batch", new { batch }, transaction, cancellationToken: ct));
            result.UnionWith(rows);
        }

        return result;
    }

    private static async Task AssignAsync(DbConnection connection, DbTransaction transaction, IReadOnlyList<long> ids, int groupId, CancellationToken ct)
    {
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT IGNORE INTO keyword_group_members (keyword_id, group_id) VALUES (@KeywordId, @GroupId)",
            ids.Select(id => new { KeywordId = id, GroupId = groupId }),
            transaction,
            cancellationToken: ct));
    }

    private static bool HasMetrics(KeywordMetrics metrics) => metrics != KeywordMetrics.Empty;

    private static string? FormatCompetition(Competition? competition) => competition?.ToString().ToUpperInvariant();

    private static Competition? ParseCompetition(string? value) =>
        Enum.TryParse<Competition>(value, ignoreCase: true, out var parsed) ? parsed : null;

    // Lớp có setter (không dùng record theo vị trí): Dapper tự đổi kiểu cột (INT/TINYINT/BIGINT) sang kiểu thuộc tính.
    private sealed class KeywordRow
    {
        public long Id { get; set; }

        public string Text { get; set; } = "";

        public long? AvgMonthlySearches { get; set; }

        public string? Competition { get; set; }

        public int? CompetitionIndex { get; set; }

        public long? LowBidMicros { get; set; }

        public long? HighBidMicros { get; set; }

        public string Source { get; set; } = "";

        public DateTime? MetricsUpdatedAt { get; set; }

        public long LsiCount { get; set; }
    }

    private sealed class GroupRow
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    private sealed class MemberRow
    {
        public long KeywordId { get; set; }

        public int GroupId { get; set; }
    }

    private sealed class KeyIdRow
    {
        public long Id { get; set; }

        public string TextKey { get; set; } = "";
    }

    private sealed class LsiRow
    {
        public long Id { get; set; }

        public string Text { get; set; } = "";

        public long? AvgMonthlySearches { get; set; }

        public string Source { get; set; } = "";
    }

    private sealed class LsiOwnerRow
    {
        public long Id { get; set; }

        public long KeywordId { get; set; }

        public string Text { get; set; } = "";
    }

    private sealed class KeyTextRow
    {
        public string TextKey { get; set; } = "";

        public string Text { get; set; } = "";
    }
}
