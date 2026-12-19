namespace ContentFactory.Shell.Wpf.ViewModels;

public enum AppPage
{
    Campaigns,
    Crawler,
    Settings,
}

/// <summary>A navigation entry for a module that is not built yet.</summary>
/// <param name="Glyph">Segoe Fluent Icons code point.</param>
public sealed record NavItem(string Title, string Glyph);
