namespace ContentFactory.SeoAudit.Application;

public interface ISeoAuditor
{
    /// <summary>
    /// Scores one page. Without a <paramref name="keyword"/> the first H1, else the title, is used as a guess.
    /// Pure and thread-safe: safe to call from crawl workers.
    /// </summary>
    /// <param name="lsi">The keyword's LSI list from the keyword bank; scored only when <paramref name="keyword"/> is given.</param>
    SeoReport Audit(Uri url, string html, string? keyword, IReadOnlyList<string>? lsi = null);
}
