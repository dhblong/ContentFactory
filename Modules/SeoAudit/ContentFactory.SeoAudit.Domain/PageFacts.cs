namespace ContentFactory.SeoAudit.Domain;

/// <summary>
/// What the rules read from one page. <paramref name="Content"/> is the main text (no menus, header, footer);
/// <paramref name="ParagraphWords"/> holds the word count of each paragraph; <paramref name="ImageAlts"/> holds one entry per image (null = no alt).
/// </summary>
public sealed record PageFacts(
    Uri Url,
    string? Title,
    string? MetaDescription,
    IReadOnlyList<string> H1s,
    IReadOnlyList<string> SubHeadings,
    string Content,
    IReadOnlyList<int> ParagraphWords,
    IReadOnlyList<string?> ImageAlts,
    int InternalLinks,
    int ExternalLinks,
    string? Canonical,
    bool Noindex);
