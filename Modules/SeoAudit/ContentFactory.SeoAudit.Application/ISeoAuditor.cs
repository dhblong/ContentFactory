namespace ContentFactory.SeoAudit.Application;

public interface ISeoAuditor
{
    /// <summary>
    /// Scores one page. Without a <paramref name="keyword"/> the first H1, else the title, is used as a guess.
    /// Pure and thread-safe: safe to call from crawl workers.
    /// </summary>
    SeoReport Audit(Uri url, string html, string? keyword);
}
