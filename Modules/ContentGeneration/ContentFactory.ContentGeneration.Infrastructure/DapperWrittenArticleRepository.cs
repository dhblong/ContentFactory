using System.Data.Common;
using System.Text.Json;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Persistence.Abstractions;
using Dapper;

namespace ContentFactory.ContentGeneration.Infrastructure;

internal sealed class DapperWrittenArticleRepository(IDbConnectionFactory connections) : IWrittenArticleRepository
{
    private const string OneArticle = "campaign_id = @campaignId AND topic_id = @TopicId AND variant = @Variant";

    private const string VersionColumns =
        """
        v.number AS Number, v.title AS Title, v.meta AS Meta, v.body AS Body, v.prompt_hash AS PromptHash, v.ai_name AS AiName, v.model AS Model,
        v.input_tokens AS InputTokens, v.output_tokens AS OutputTokens, v.tokens_estimated AS TokensEstimated,
        v.input_price AS InputPrice, v.output_price AS OutputPrice, v.attempts AS Attempts, v.created_at AS CreatedAt, v.source AS Source
        """;

    public async Task<IReadOnlyList<ArticleRecord>> ListAsync(Guid campaignId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<ArticleRow>(new CommandDefinition(
            $"""
            SELECT a.topic_id AS TopicId, a.variant AS Variant, a.position AS Position, a.status AS Status, a.system_prompt AS SystemPrompt, a.user_prompt AS UserPrompt,
                   a.main_keyword AS MainKeyword, a.word_count AS WordCount, a.social AS Social, a.error AS Error, {VersionColumns},
                   CASE WHEN a.reviewed_number = a.current_number THEN a.review_decision END AS Decision, a.review_note AS Note,
                   EXISTS (SELECT 1 FROM generated_article_versions r
                           WHERE r.campaign_id = a.campaign_id AND r.topic_id = a.topic_id AND r.variant = a.variant AND r.number > a.current_number AND r.source = 'Revised') AS RevisedAfter,
                   s.points AS Points, s.findings AS Findings, s.claims AS Claims, s.guide_hash AS GuideHash, s.ai_name AS ScoreAi, s.created_at AS ScoredAt
            FROM generated_articles a
            LEFT JOIN generated_article_versions v
                ON v.campaign_id = a.campaign_id AND v.topic_id = a.topic_id AND v.variant = a.variant AND v.number = a.current_number
            LEFT JOIN generated_article_scores s
                ON s.campaign_id = v.campaign_id AND s.topic_id = v.topic_id AND s.variant = v.variant AND s.number = v.number
            WHERE a.campaign_id = @campaignId ORDER BY a.position, a.variant
            """,
            new { campaignId },
            cancellationToken: ct));
        return
        [
            .. rows.Select(r => new ArticleRecord(
                new ArticleJob(new ArticleKey(r.TopicId, r.Variant), r.Position, r.SystemPrompt, r.UserPrompt, r.MainKeyword, r.WordCount, r.Social),
                Enum.Parse<ArticleStatus>(r.Status), r.Error, r.Number is null ? null : r.ToArticle())
            {
                Review = r.ToReview(),
            }),
        ];
    }

    public async Task<WritingSpend> GetSpendAsync(Guid campaignId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleAsync<SpendRow>(new CommandDefinition(
            """
            SELECT COALESCE(SUM(input_tokens + output_tokens), 0) AS Tokens, COALESCE(SUM(cost_usd), 0) AS Usd,
                   COALESCE(SUM(CASE WHEN cost_usd IS NULL THEN input_tokens + output_tokens ELSE 0 END), 0) AS UnpricedTokens
            FROM generation_usage WHERE campaign_id = @campaignId
            """,
            new { campaignId },
            cancellationToken: ct));
        return new WritingSpend((long)row.Tokens, row.Usd, (long)row.UnpricedTokens);
    }

    public async Task<WritingSettings> GetSettingsAsync(Guid campaignId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<SettingsRow>(new CommandDefinition(
            "SELECT ai_name AS AiName, parallel AS Parallel, cap_usd AS CapUsd, cap_tokens AS CapTokens FROM generation_settings WHERE campaign_id = @campaignId",
            new { campaignId },
            cancellationToken: ct));
        return row is null ? WritingSettings.Default : new WritingSettings(row.AiName, row.Parallel, row.CapUsd, row.CapTokens);
    }

    public Task SaveSettingsAsync(Guid campaignId, WritingSettings settings, CancellationToken ct) => ExecuteAsync(
        """
        INSERT INTO generation_settings (campaign_id, ai_name, parallel, cap_usd, cap_tokens) VALUES (@campaignId, @AiName, @Parallel, @CapUsd, @CapTokens)
        ON DUPLICATE KEY UPDATE ai_name = VALUES(ai_name), parallel = VALUES(parallel), cap_usd = VALUES(cap_usd), cap_tokens = VALUES(cap_tokens)
        """,
        new { campaignId, settings.AiName, settings.Parallel, settings.CapUsd, settings.CapTokens },
        ct);

    public async Task EnqueueAsync(Guid campaignId, IReadOnlyList<ArticleJob> jobs, DateTime now, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT IGNORE INTO generated_articles (campaign_id, topic_id, variant, position, status, system_prompt, user_prompt, social, updated_at)
            VALUES (@campaignId, @TopicId, @Variant, @Position, 'Waiting', '', '', @Social, @now)
            """,
            Parameters(),
            transaction,
            cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            $"""
            UPDATE generated_articles
            SET status = 'Waiting', error = NULL, lease_owner = NULL, lease_until = NULL, position = @Position, system_prompt = @System, user_prompt = @User,
                main_keyword = @MainKeyword, word_count = @WordCount, social = @Social, updated_at = @now
            WHERE {OneArticle} AND (status <> 'Writing' OR lease_until < @now)
            """,
            Parameters(),
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);

        IEnumerable<object> Parameters() => jobs.Select(j => new
        {
            campaignId, j.Key.TopicId, j.Key.Variant, j.Position, j.System, j.User, j.MainKeyword, j.WordCount, j.Social, now,
        });
    }

    public Task<bool> ClaimAsync(Guid campaignId, ArticleKey key, Guid owner, DateTime now, DateTime until, CancellationToken ct) => ExecuteAsync(
        $"""
        UPDATE generated_articles SET status = 'Writing', error = NULL, lease_owner = @owner, lease_until = @until, updated_at = @now
        WHERE {OneArticle} AND (status = 'Waiting' OR (status = 'Writing' AND lease_until < @now))
        """,
        new { campaignId, key.TopicId, key.Variant, owner, now, until },
        ct);

    public Task RenewAsync(Guid owner, DateTime until, CancellationToken ct) =>
        ExecuteAsync("UPDATE generated_articles SET lease_until = @until WHERE lease_owner = @owner AND status = 'Writing'", new { owner, until }, ct);

    public Task ReleaseAsync(Guid campaignId, ArticleKey key, Guid owner, CancellationToken ct) => ExecuteAsync(
        $"UPDATE generated_articles SET status = 'Waiting', lease_owner = NULL, lease_until = NULL WHERE {OneArticle} AND lease_owner = @owner",
        new { campaignId, key.TopicId, key.Variant, owner },
        ct);

    public Task FailAsync(Guid campaignId, ArticleKey key, Guid owner, string error, CancellationToken ct) => ExecuteAsync(
        $"UPDATE generated_articles SET status = 'Failed', error = @error, lease_owner = NULL, lease_until = NULL WHERE {OneArticle} AND lease_owner = @owner",
        new { campaignId, key.TopicId, key.Variant, owner, error },
        ct);

    public async Task<WrittenArticle?> CompleteAsync(Guid campaignId, ArticleKey key, Guid owner, WrittenArticle article, string prompt, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        // Khóa dòng bài trước: bài bị xóa hoặc đã sang cửa sổ khác thì không lưu.
        var found = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            $"SELECT 1 FROM generated_articles WHERE {OneArticle} AND lease_owner = @owner FOR UPDATE",
            new { campaignId, key.TopicId, key.Variant, owner },
            transaction,
            cancellationToken: ct));
        if (found is null)
        {
            return null;
        }

        var number = await InsertVersionAsync(connection, transaction, campaignId, key, article, prompt, ct);
        await connection.ExecuteAsync(new CommandDefinition(
            $"UPDATE generated_articles SET status = 'Done', error = NULL, current_number = @number, lease_owner = NULL, lease_until = NULL, updated_at = @CreatedAt WHERE {OneArticle}",
            new { campaignId, key.TopicId, key.Variant, number, article.CreatedAt },
            transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return article with { Number = number };
    }

    public async Task<WrittenArticle?> AddVersionAsync(
        Guid campaignId, ArticleKey key, int expected, WrittenArticle article, string prompt, ArticleScore? score, bool makeCurrent, bool onlyUndecided, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var found = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            $"""
            SELECT 1 FROM generated_articles
            WHERE {OneArticle} AND current_number = @expected AND status <> 'Writing'
                AND (@onlyUndecided = FALSE OR reviewed_number IS NULL OR reviewed_number <> current_number OR review_decision = 'Pending')
            FOR UPDATE
            """,
            new { campaignId, key.TopicId, key.Variant, expected, onlyUndecided },
            transaction,
            cancellationToken: ct));
        if (found is null)
        {
            return null;
        }

        var number = await InsertVersionAsync(connection, transaction, campaignId, key, article, prompt, ct);
        if (score is not null)
        {
            await connection.ExecuteAsync(new CommandDefinition(InsertScore, ScoreParameters(campaignId, key, number, score), transaction, cancellationToken: ct));
        }

        if (makeCurrent)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                $"UPDATE generated_articles SET current_number = @number, updated_at = @CreatedAt WHERE {OneArticle}",
                new { campaignId, key.TopicId, key.Variant, number, article.CreatedAt },
                transaction,
                cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
        return article with { Number = number };
    }

    public async Task<bool> SaveScoreAsync(Guid campaignId, ArticleKey key, int number, ArticleScore score, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var found = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
            $"SELECT 1 FROM generated_article_versions WHERE {OneArticle} AND number = @number FOR UPDATE",
            new { campaignId, key.TopicId, key.Variant, number },
            transaction,
            cancellationToken: ct));
        if (found is null)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition(InsertScore, ScoreParameters(campaignId, key, number, score), transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return true;
    }

    public Task<bool> DecideAsync(Guid campaignId, ArticleKey key, int number, ReviewDecision decision, string? note, CancellationToken ct) => ExecuteAsync(
        $"UPDATE generated_articles SET review_decision = @decision, review_note = @note, reviewed_number = @number, reviewed_at = UTC_TIMESTAMP(6) WHERE {OneArticle} AND current_number = @number",
        new { campaignId, key.TopicId, key.Variant, number, decision = decision.ToString(), note },
        ct);

    public async Task<ReviewSettings> GetReviewSettingsAsync(Guid campaignId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ReviewSettingsRow>(new CommandDefinition(
            "SELECT review_ai_name AS AiName, review_threshold AS Threshold, review_after_writing AS AfterWriting FROM generation_settings WHERE campaign_id = @campaignId",
            new { campaignId },
            cancellationToken: ct));
        return row is null ? ReviewSettings.Default : new ReviewSettings(row.AiName, row.Threshold, row.AfterWriting);
    }

    public Task SaveReviewSettingsAsync(Guid campaignId, ReviewSettings settings, CancellationToken ct) => ExecuteAsync(
        """
        INSERT INTO generation_settings (campaign_id, parallel, review_ai_name, review_threshold, review_after_writing)
        VALUES (@campaignId, @parallel, @AiName, @Threshold, @AfterWriting)
        ON DUPLICATE KEY UPDATE review_ai_name = VALUES(review_ai_name), review_threshold = VALUES(review_threshold), review_after_writing = VALUES(review_after_writing)
        """,
        new { campaignId, parallel = WritingSettings.DefaultParallel, settings.AiName, settings.Threshold, settings.AfterWriting },
        ct);

    private const string InsertScore =
        """
        INSERT INTO generated_article_scores (campaign_id, topic_id, variant, number, points, findings, claims, guide_hash, ai_name, created_at)
        VALUES (@campaignId, @TopicId, @Variant, @number, @Points, @findings, @claims, @GuideHash, @AiName, @CreatedAt)
        ON DUPLICATE KEY UPDATE points = VALUES(points), findings = VALUES(findings), claims = VALUES(claims), guide_hash = VALUES(guide_hash), ai_name = VALUES(ai_name),
            created_at = VALUES(created_at)
        """;

    private static object ScoreParameters(Guid campaignId, ArticleKey key, int number, ArticleScore score) => new
    {
        campaignId, key.TopicId, key.Variant, number, score.Points, findings = JsonSerializer.Serialize(score.Findings), claims = JsonSerializer.Serialize(score.Claims),
        score.GuideHash, score.AiName, score.CreatedAt,
    };

    public Task AddUsageAsync(Guid campaignId, string aiName, string model, long inputTokens, long outputTokens, bool estimated, decimal? usd, DateTime now, CancellationToken ct) => ExecuteAsync(
        """
        INSERT INTO generation_usage (campaign_id, ai_name, model, input_tokens, output_tokens, estimated, cost_usd, created_at)
        VALUES (@campaignId, @aiName, @model, @inputTokens, @outputTokens, @estimated, @usd, @now)
        """,
        new { campaignId, aiName, model, inputTokens, outputTokens, estimated, usd, now },
        ct);

    public async Task<bool> HasLiveWriterAsync(Guid campaignId, DateTime now, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM generated_articles WHERE campaign_id = @campaignId AND status = 'Writing' AND lease_until >= @now",
            new { campaignId, now },
            cancellationToken: ct)) > 0;
    }

    public async Task<int> CountWrittenAsync(Guid campaignId, Guid? topicId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return (int)await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM generated_articles WHERE campaign_id = @campaignId AND (@topicId IS NULL OR topic_id = @topicId) AND current_number IS NOT NULL",
            new { campaignId, topicId },
            cancellationToken: ct));
    }

    // Giữ lại lịch sử chi phí khi chỉ xóa một bài: tiền đó đã tiêu và vẫn tính vào mức trần.
    public Task DeleteAsync(Guid campaignId, Guid? topicId, CancellationToken ct) => topicId is null
        ? ExecuteAsync(
            """
            DELETE FROM generated_articles WHERE campaign_id = @campaignId;
            DELETE FROM generation_usage WHERE campaign_id = @campaignId;
            DELETE FROM generation_settings WHERE campaign_id = @campaignId;
            """,
            new { campaignId },
            ct)
        : ExecuteAsync("DELETE FROM generated_articles WHERE campaign_id = @campaignId AND topic_id = @topicId", new { campaignId, topicId }, ct);

    public async Task<IReadOnlyList<WrittenArticle>> ListVersionsAsync(Guid campaignId, ArticleKey key, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<ArticleRow>(new CommandDefinition(
            $"SELECT {VersionColumns} FROM generated_article_versions v WHERE {OneArticle} ORDER BY v.number DESC",
            new { campaignId, key.TopicId, key.Variant },
            cancellationToken: ct));
        return [.. rows.Select(r => r.ToArticle())];
    }

    private static async Task<int> InsertVersionAsync(
        DbConnection connection, DbTransaction transaction, Guid campaignId, ArticleKey key, WrittenArticle article, string prompt, CancellationToken ct)
    {
        var number = 1 + await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            $"SELECT COALESCE(MAX(number), 0) FROM generated_article_versions WHERE {OneArticle}",
            new { campaignId, key.TopicId, key.Variant },
            transaction,
            cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO generated_article_versions
                (campaign_id, topic_id, variant, number, title, meta, body, prompt, prompt_hash, ai_name, model, input_tokens, output_tokens, tokens_estimated, input_price, output_price, attempts, created_at, source)
            VALUES
                (@campaignId, @TopicId, @Variant, @number, @Title, @Meta, @Body, @prompt, @PromptHash, @AiName, @Model, @InputTokens, @OutputTokens, @TokensEstimated, @InputPrice, @OutputPrice, @Attempts, @CreatedAt, @source)
            """,
            new
            {
                campaignId, key.TopicId, key.Variant, number, article.Title, article.Meta, article.Body, prompt, article.PromptHash, article.AiName, article.Model,
                article.InputTokens, article.OutputTokens, article.TokensEstimated, article.InputPrice, article.OutputPrice, article.Attempts, article.CreatedAt,
                source = article.Source.ToString(),
            },
            transaction,
            cancellationToken: ct));
        return number;
    }

    private async Task<bool> ExecuteAsync(string sql, object parameters, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        return await connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: ct)) > 0;
    }

    private sealed class ReviewSettingsRow
    {
        public string? AiName { get; set; }

        public int Threshold { get; set; }

        public bool AfterWriting { get; set; }
    }

    private sealed class SpendRow
    {
        public decimal Tokens { get; set; }

        public decimal Usd { get; set; }

        public decimal UnpricedTokens { get; set; }
    }

    private sealed class SettingsRow
    {
        public string? AiName { get; set; }

        public int Parallel { get; set; }

        public decimal? CapUsd { get; set; }

        public long? CapTokens { get; set; }
    }

    private sealed class ArticleRow
    {
        public Guid TopicId { get; set; }

        public int Variant { get; set; }

        public int Position { get; set; }

        public string Status { get; set; } = "";

        public string SystemPrompt { get; set; } = "";

        public string UserPrompt { get; set; } = "";

        public string? MainKeyword { get; set; }

        public int? WordCount { get; set; }

        public bool Social { get; set; }

        public string? Error { get; set; }

        public int? Number { get; set; }

        public string? Title { get; set; }

        public string? Meta { get; set; }

        public string? Body { get; set; }

        public string? PromptHash { get; set; }

        public string? AiName { get; set; }

        public string? Model { get; set; }

        public long InputTokens { get; set; }

        public long OutputTokens { get; set; }

        public bool TokensEstimated { get; set; }

        public decimal? InputPrice { get; set; }

        public decimal? OutputPrice { get; set; }

        public int Attempts { get; set; }

        public DateTime CreatedAt { get; set; }

        public string? Source { get; set; }

        public string? Decision { get; set; }

        public string? Note { get; set; }

        public bool RevisedAfter { get; set; }

        public int? Points { get; set; }

        public string? Findings { get; set; }

        public string? Claims { get; set; }

        public string? GuideHash { get; set; }

        public string? ScoreAi { get; set; }

        public DateTime ScoredAt { get; set; }

        public ArticleReview ToReview() => new(
            Decision is null ? ReviewDecision.Pending : Enum.Parse<ReviewDecision>(Decision),
            Decision is null ? null : Note,
            Points is not { } points ? null : new ArticleScore(
                points, JsonSerializer.Deserialize<List<StyleFinding>>(Findings!)!, JsonSerializer.Deserialize<List<string>>(Claims!)!, GuideHash ?? "", ScoreAi ?? "", ScoredAt),
            RevisedAfter || Source == nameof(ArticleSource.Revised));

        public WrittenArticle ToArticle() => new(
            Number ?? 0, Title, Meta, Body ?? "", PromptHash ?? "", AiName ?? "", Model ?? "", InputTokens, OutputTokens, TokensEstimated, InputPrice, OutputPrice, Attempts, CreatedAt)
        {
            Source = Enum.Parse<ArticleSource>(Source ?? nameof(ArticleSource.Written)),
        };
    }
}
