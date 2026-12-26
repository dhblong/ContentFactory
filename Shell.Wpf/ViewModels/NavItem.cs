namespace ContentFactory.Shell.Wpf.ViewModels;

public enum AppPage
{
    Campaigns,
    Keywords,
    WritingStyles,
    BusinessFacts,
    PromptTemplates,
    Crawler,
    Settings,
}

/// <summary>A navigation entry for a module that is not built yet.</summary>
/// <param name="Glyph">Font Awesome 6 Free Solid code point.</param>
public sealed record NavItem(string Title, string Glyph);
