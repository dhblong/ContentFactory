namespace ContentFactory.SeoAudit.Application;

/// <summary>Stored audits, per source, and the focus keyword chosen for each page of a website.</summary>
public interface ISeoHistory
{
    /// <summary>Keyword per page (key: url hash) for the website <paramref name="host"/>.</summary>
    Task<IReadOnlyDictionary<string, string>> LoadKeywordsAsync(string host, CancellationToken ct);

    /// <summary>Remembers the page's keyword; empty or whitespace forgets it.</summary>
    Task SetKeywordAsync(string host, string urlHash, string? keyword, CancellationToken ct);

    /// <summary>Saves the audits of a source and its summary, in one transaction.</summary>
    Task SaveAsync(string sourceType, Guid sourceId, IReadOnlyList<PageAudit> audits, CancellationToken ct);

    /// <summary>Replaces (or adds) one page's audit and recomputes the source's summary.</summary>
    Task ReplaceAsync(string sourceType, Guid sourceId, PageAudit audit, CancellationToken ct);

    Task<IReadOnlyList<PageAudit>> LoadAsync(Guid sourceId, CancellationToken ct);

    /// <summary>Summaries of the sources that have one.</summary>
    Task<IReadOnlyDictionary<Guid, SeoSummary>> LoadSummariesAsync(IReadOnlyCollection<Guid> sourceIds, CancellationToken ct);

    Task DeleteAsync(Guid sourceId, CancellationToken ct);
}
