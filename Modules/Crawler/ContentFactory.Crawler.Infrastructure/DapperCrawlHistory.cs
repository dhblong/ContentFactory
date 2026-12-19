using System.Data.Common;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContentFactory.Crawler.Application;
using ContentFactory.Persistence.Abstractions;
using Dapper;

namespace ContentFactory.Crawler.Infrastructure;

internal sealed class DapperCrawlHistory(IDbConnectionFactory connections, TimeProvider clock) : ICrawlHistory
{
    // Keeps each statement well under MariaDB's default 16 MB packet even with 2 KB URLs.
    private const int PageBatch = 500;
    private const int LinkBatch = 1000;

    private const string RunColumns =
        "r.id AS Id, s.host AS Host, r.start_url AS StartUrl, r.max_pages AS MaxPages, r.max_depth AS MaxDepth, r.threads AS Threads, " +
        "r.delay_ms AS DelayMs, r.respect_robots AS RespectRobots, r.status AS Status, r.error AS Error, r.started_at AS StartedAt, " +
        "r.finished_at AS FinishedAt, r.pages_crawled AS Pages, r.avg_response_ms AS AvgResponseMs, r.error_count AS Errors, " +
        "r.redirect_count AS Redirects, r.missing_title_count AS MissingTitle, r.duplicate_title_count AS DuplicateTitle, " +
        "r.missing_meta_count AS MissingMeta, r.missing_h1_count AS MissingH1, r.noindex_count AS Noindex";

    public async Task SaveAsync(CrawlRunInfo run, CrawlResults results, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO crawl_sites (id, host, created_at) VALUES (@Id, @Host, @Now) ON DUPLICATE KEY UPDATE id = id",
            new { Id = Guid.NewGuid(), run.Host, Now = clock.GetUtcNow().UtcDateTime }, transaction, cancellationToken: ct));
        var siteId = await connection.ExecuteScalarAsync<Guid>(new CommandDefinition(
            "SELECT id FROM crawl_sites WHERE host = @Host", new { run.Host }, transaction, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO crawl_runs (id, site_id, start_url, max_pages, max_depth, threads, delay_ms, respect_robots, status, error,
                started_at, finished_at, pages_crawled, avg_response_ms, error_count, redirect_count, missing_title_count,
                duplicate_title_count, missing_meta_count, missing_h1_count, noindex_count)
            VALUES (@Id, @SiteId, @StartUrl, @MaxPages, @MaxDepth, @Threads, @DelayMs, @RespectRobots, @Status, @Error,
                @StartedAt, @FinishedAt, @Pages, @AvgResponseMs, @Errors, @Redirects, @MissingTitle,
                @DuplicateTitle, @MissingMeta, @MissingH1, @Noindex)
            """,
            new
            {
                run.Id,
                SiteId = siteId,
                StartUrl = Cut(run.StartUrl.AbsoluteUri, 2048),
                run.Options.MaxPages,
                run.Options.MaxDepth,
                run.Options.Threads,
                run.Options.DelayMs,
                run.Options.RespectRobots,
                Status = run.Status.ToString(),
                Error = Cut(run.Error, 1000),
                StartedAt = run.StartedAt.UtcDateTime,
                FinishedAt = run.FinishedAt.UtcDateTime,
                run.Stats.Pages,
                run.Stats.AvgResponseMs,
                run.Stats.Errors,
                run.Stats.Redirects,
                run.Stats.MissingTitle,
                run.Stats.DuplicateTitle,
                run.Stats.MissingMeta,
                run.Stats.MissingH1,
                run.Stats.Noindex,
            },
            transaction,
            cancellationToken: ct));

        var pages = results.Pages.DistinctBy(p => p.Url.AbsoluteUri).ToList();
        foreach (var batch in pages.Chunk(PageBatch))
        {
            await InsertPagesAsync(connection, transaction, run.Id, batch, results, ct);
        }

        var links = pages.SelectMany(p => p.InternalLinks.DistinctBy(l => l.AbsoluteUri).Select(l => (Source: CrawlKeys.UrlHash(p.Url), Target: l.AbsoluteUri)));
        foreach (var batch in links.Chunk(LinkBatch))
        {
            var sql = new StringBuilder("INSERT INTO crawl_links (run_id, source_url_hash, target_url) VALUES ");
            var parameters = new DynamicParameters();
            parameters.Add("RunId", run.Id);
            for (var i = 0; i < batch.Length; i++)
            {
                sql.Append(i == 0 ? string.Empty : ", ").Append($"(@RunId, @S{i}, @T{i})");
                parameters.Add($"S{i}", batch[i].Source);
                parameters.Add($"T{i}", Cut(batch[i].Target, 2048));
            }

            await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
        }

        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<CrawlRunInfo>> ListAsync(string host, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var rows = await connection.QueryAsync<RunRow>(new CommandDefinition(
            $"SELECT {RunColumns} FROM crawl_runs r JOIN crawl_sites s ON s.id = r.site_id WHERE s.host = @host ORDER BY r.started_at DESC",
            new { host },
            cancellationToken: ct));
        return [.. rows.Select(ToRun)];
    }

    public async Task<IReadOnlyList<CrawledPage>> LoadPagesAsync(Guid runId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        var links = (await connection.QueryAsync<LinkRow>(new CommandDefinition(
                "SELECT source_url_hash AS Source, target_url AS Target FROM crawl_links WHERE run_id = @runId ORDER BY id",
                new { runId },
                cancellationToken: ct)))
            .GroupBy(l => l.Source, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Uri>)[.. g.Select(l => new Uri(l.Target))], StringComparer.Ordinal);

        var rows = await connection.QueryAsync<PageRow>(new CommandDefinition(
            """
            SELECT url AS Url, url_hash AS UrlHash, depth AS Depth, status_code AS StatusCode, error AS Error, response_ms AS ResponseMs,
                   content_type AS ContentType, title AS Title, meta_description AS MetaDescription, headings_json AS HeadingsJson,
                   canonical AS Canonical, noindex AS Noindex, word_count AS WordCount, redirect_to AS RedirectTo
            FROM crawl_pages WHERE run_id = @runId ORDER BY id
            """,
            new { runId },
            cancellationToken: ct));

        return [.. rows.Select(r => new CrawledPage(
            new Uri(r.Url),
            r.Depth,
            r.StatusCode,
            r.Error,
            r.ResponseMs,
            r.ContentType,
            r.Title,
            r.MetaDescription,
            [.. (JsonSerializer.Deserialize<HeadingJson[]>(r.HeadingsJson) ?? []).Select(h => new Heading(h.Level, h.Text))],
            r.Canonical,
            r.Noindex,
            r.WordCount,
            r.RedirectTo is null ? null : new Uri(r.RedirectTo),
            links.GetValueOrDefault(r.UrlHash) ?? []))];
    }

    public async Task DeleteAsync(Guid runId, CancellationToken ct)
    {
        await using var connection = await connections.OpenConnectionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM crawl_runs WHERE id = @runId", new { runId }, cancellationToken: ct));
    }

    private static async Task InsertPagesAsync(
        DbConnection connection, DbTransaction transaction, Guid runId, CrawledPage[] batch, CrawlResults results, CancellationToken ct)
    {
        var sql = new StringBuilder(
            "INSERT INTO crawl_pages (run_id, url, url_hash, depth, status_code, error, response_ms, content_type, title, meta_description, " +
            "first_h1, h1_count, word_count, canonical, noindex, redirect_to, inlinks, issues, headings_json) VALUES ");
        var parameters = new DynamicParameters();
        parameters.Add("RunId", runId);
        for (var i = 0; i < batch.Length; i++)
        {
            var page = batch[i];
            var h1 = page.Headings.Where(h => h.Level == 1).ToList();
            sql.Append(i == 0 ? string.Empty : ", ").Append(
                $"(@RunId, @Url{i}, @Hash{i}, @Depth{i}, @Status{i}, @Error{i}, @Ms{i}, @Type{i}, @Title{i}, @Meta{i}, " +
                $"@H1{i}, @H1Count{i}, @Words{i}, @Canonical{i}, @Noindex{i}, @Redirect{i}, @Inlinks{i}, @Issues{i}, @Headings{i})");
            parameters.Add($"Url{i}", Cut(page.Url.AbsoluteUri, 2048));
            parameters.Add($"Hash{i}", CrawlKeys.UrlHash(page.Url));
            parameters.Add($"Depth{i}", page.Depth);
            parameters.Add($"Status{i}", page.StatusCode);
            parameters.Add($"Error{i}", Cut(page.Error, 1000));
            parameters.Add($"Ms{i}", page.ResponseMs);
            parameters.Add($"Type{i}", Cut(page.ContentType, 200));
            parameters.Add($"Title{i}", Cut(page.Title, 1000));
            parameters.Add($"Meta{i}", Cut(page.MetaDescription, 2000));
            parameters.Add($"H1{i}", Cut(h1.FirstOrDefault()?.Text, 1000));
            parameters.Add($"H1Count{i}", h1.Count);
            parameters.Add($"Words{i}", page.WordCount);
            parameters.Add($"Canonical{i}", Cut(page.Canonical, 2048));
            parameters.Add($"Noindex{i}", page.Noindex);
            parameters.Add($"Redirect{i}", Cut(page.RedirectTo?.AbsoluteUri, 2048));
            parameters.Add($"Inlinks{i}", results.InlinksOf(page.Url).Count);
            parameters.Add($"Issues{i}", (int)results.IssuesOf(page));
            parameters.Add($"Headings{i}", JsonSerializer.Serialize(page.Headings.Select(h => new HeadingJson(h.Level, h.Text))));
        }

        await connection.ExecuteAsync(new CommandDefinition(sql.ToString(), parameters, transaction, cancellationToken: ct));
    }

    private static CrawlRunInfo ToRun(RunRow r) => new(
        r.Id,
        r.Host,
        new Uri(r.StartUrl),
        new CrawlOptions(r.MaxPages, r.MaxDepth, r.Threads, r.DelayMs, r.RespectRobots),
        Enum.Parse<CrawlRunStatus>(r.Status),
        r.Error,
        AsUtc(r.StartedAt),
        AsUtc(r.FinishedAt),
        new CrawlRunStats(r.Pages, r.AvgResponseMs, r.Errors, r.Redirects, r.MissingTitle, r.DuplicateTitle, r.MissingMeta, r.MissingH1, r.Noindex));

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max];

    private static DateTimeOffset AsUtc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record HeadingJson([property: JsonPropertyName("l")] int Level, [property: JsonPropertyName("t")] string Text);

    private sealed class RunRow
    {
        public Guid Id { get; set; }
        public string Host { get; set; } = string.Empty;
        public string StartUrl { get; set; } = string.Empty;
        public int MaxPages { get; set; }
        public int MaxDepth { get; set; }
        public int Threads { get; set; }
        public int DelayMs { get; set; }
        public bool RespectRobots { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Error { get; set; }
        public DateTime StartedAt { get; set; }
        public DateTime FinishedAt { get; set; }
        public int Pages { get; set; }
        public int AvgResponseMs { get; set; }
        public int Errors { get; set; }
        public int Redirects { get; set; }
        public int MissingTitle { get; set; }
        public int DuplicateTitle { get; set; }
        public int MissingMeta { get; set; }
        public int MissingH1 { get; set; }
        public int Noindex { get; set; }
    }

    private sealed class PageRow
    {
        public string Url { get; set; } = string.Empty;
        public string UrlHash { get; set; } = string.Empty;
        public int Depth { get; set; }
        public int? StatusCode { get; set; }
        public string? Error { get; set; }
        public int ResponseMs { get; set; }
        public string? ContentType { get; set; }
        public string? Title { get; set; }
        public string? MetaDescription { get; set; }
        public string HeadingsJson { get; set; } = "[]";
        public string? Canonical { get; set; }
        public bool Noindex { get; set; }
        public int WordCount { get; set; }
        public string? RedirectTo { get; set; }
    }

    private sealed class LinkRow
    {
        public string Source { get; set; } = string.Empty;
        public string Target { get; set; } = string.Empty;
    }
}
