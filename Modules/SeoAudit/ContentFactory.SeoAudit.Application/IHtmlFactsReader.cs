using ContentFactory.SeoAudit.Domain;

namespace ContentFactory.SeoAudit.Application;

/// <summary>Reads the facts the SEO rules need from a page's HTML.</summary>
public interface IHtmlFactsReader
{
    PageFacts Read(Uri url, string html);
}
