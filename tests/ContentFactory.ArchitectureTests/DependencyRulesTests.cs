using System.Xml.Linq;

namespace ContentFactory.ArchitectureTests;

public sealed class DependencyRulesTests
{
    private const string BuildingBlocks = "ContentFactory.BuildingBlocks";
    private const string PersistenceAbstractions = "ContentFactory.Persistence.Abstractions";
    private const string PersistenceMariaDb = "ContentFactory.Persistence.MariaDb";
    private const string Markup = "ContentFactory.Markup";
    private const string Ai = "ContentFactory.Ai";
    private const string Shell = "Shell.Wpf";

    private static readonly string[] Modules = ["Campaigns", "PromptEngine", "ContentGeneration", "PublishingExport", "Settings", "Crawler", "SeoAudit", "GoogleServices", "Keywords", "WritingStyles", "BusinessFacts"];

    private static readonly Dictionary<string, string[]> ExpectedReferences = BuildExpectedReferences();

    private static readonly Dictionary<string, XDocument> Projects = LoadProjects();

    public static TheoryData<string> ProjectNames => new(ExpectedReferences.Keys);

    [Theory]
    [MemberData(nameof(ProjectNames))]
    public void Project_references_match_the_allowed_dependency_direction(string project)
    {
        Assert.True(Projects.ContainsKey(project), $"Project '{project}' was not found.");

        var actual = Projects[project]
            .Descendants("ProjectReference")
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value))
            .Order();

        Assert.Equal(ExpectedReferences[project].Order(), actual);
    }

    [Fact]
    public void Every_project_is_covered_by_the_rules()
    {
        Assert.Equal(ExpectedReferences.Keys.Order(), Projects.Keys.Order());
    }

    [Fact]
    public void Only_the_shell_references_a_concrete_database_provider()
    {
        var offenders = Projects
            .Where(p => p.Key != Shell)
            .Where(p => p.Value.Descendants("ProjectReference")
                .Any(r => r.Attribute("Include")!.Value.Contains(PersistenceMariaDb, StringComparison.Ordinal)))
            .Select(p => p.Key);

        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("Domain")]
    public void Domain_projects_have_no_package_dependencies(string layer)
    {
        var offenders = Modules
            .Select(m => $"ContentFactory.{m}.{layer}")
            .Where(p => Projects[p].Descendants("PackageReference").Any());

        Assert.Empty(offenders);
    }

    [Fact]
    public void Persistence_abstractions_have_no_package_dependencies()
    {
        Assert.Empty(Projects[PersistenceAbstractions].Descendants("PackageReference"));
    }

    [Fact]
    public void Only_the_mariadb_provider_references_database_driver_packages()
    {
        string[] drivers = ["MySqlConnector", "dbup-mysql"];

        var offenders = Projects
            .Where(p => p.Key != PersistenceMariaDb)
            .Where(p => p.Value.Descendants("PackageReference")
                .Any(r => drivers.Contains(r.Attribute("Include")!.Value, StringComparer.OrdinalIgnoreCase)))
            .Select(p => p.Key);

        Assert.Empty(offenders);
    }

    [Fact]
    public void Database_driver_packages_are_not_exposed_to_referencing_projects()
    {
        var exposed = Projects[PersistenceMariaDb]
            .Descendants("PackageReference")
            .Where(r => r.Attribute("PrivateAssets")?.Value != "compile")
            .Select(r => r.Attribute("Include")!.Value);

        Assert.Empty(exposed);
    }

    [Fact]
    public void Markup_parser_packages_are_not_exposed_to_referencing_projects()
    {
        string[] parsers = ["AngleSharp", "Markdig", "ReverseMarkdown"];
        var references = Projects[Markup].Descendants("PackageReference")
            .Where(r => parsers.Contains(r.Attribute("Include")!.Value))
            .ToList();

        Assert.Equal(parsers.Length, references.Count);
        Assert.All(references, r => Assert.Equal("compile", r.Attribute("PrivateAssets")?.Value));
    }

    [Fact]
    public void Crawler_parser_package_is_not_exposed_to_referencing_projects()
    {
        var angleSharp = Projects["ContentFactory.Crawler.Infrastructure"].Descendants("PackageReference")
            .Single(r => r.Attribute("Include")!.Value == "AngleSharp");

        Assert.Equal("compile", angleSharp.Attribute("PrivateAssets")?.Value);
    }

    [Theory]
    [InlineData("Google.GenAI")]
    [InlineData("Anthropic")]
    public void Ai_packages_are_not_exposed_to_referencing_projects(string package)
    {
        var reference = Projects[Ai].Descendants("PackageReference")
            .Single(r => r.Attribute("Include")!.Value == package);

        Assert.Equal("compile", reference.Attribute("PrivateAssets")?.Value);
    }

    [Fact]
    public void Seo_audit_parser_package_is_not_exposed_to_referencing_projects()
    {
        var angleSharp = Projects["ContentFactory.SeoAudit.Infrastructure"].Descendants("PackageReference")
            .Single(r => r.Attribute("Include")!.Value == "AngleSharp");

        Assert.Equal("compile", angleSharp.Attribute("PrivateAssets")?.Value);
    }

    [Fact]
    public void Crawler_and_seo_audit_modules_do_not_reference_each_other()
    {
        var offenders = Projects
            .Where(p => p.Key.StartsWith("ContentFactory.Crawler.", StringComparison.Ordinal) || p.Key.StartsWith("ContentFactory.SeoAudit.", StringComparison.Ordinal))
            .SelectMany(p => p.Value.Descendants("ProjectReference")
                .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value))
                .Where(target => (p.Key.Contains(".Crawler.", StringComparison.Ordinal) && target.Contains(".SeoAudit.", StringComparison.Ordinal))
                    || (p.Key.Contains(".SeoAudit.", StringComparison.Ordinal) && target.Contains(".Crawler.", StringComparison.Ordinal)))
                .Select(target => $"{p.Key} -> {target}"));

        Assert.Empty(offenders);
    }

    [Fact]
    public void Crawler_and_seo_audit_tables_have_no_foreign_keys_to_each_other()
    {
        var scripts = Directory.EnumerateFiles(SolutionRoot(), "*.sql", SearchOption.AllDirectories)
            .Where(p => p.Contains("Crawler", StringComparison.Ordinal) || p.Contains("SeoAudit", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(scripts);
        foreach (var script in scripts)
        {
            var text = File.ReadAllText(script);
            var foreign = script.Contains("Crawler", StringComparison.Ordinal) ? "seo_" : "crawl_";
            Assert.DoesNotContain($"REFERENCES {foreign}", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string SolutionRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "ContentFactory.sln")))
        {
            root = root.Parent;
        }

        return Path.Combine(root.FullName, "Modules");
    }

    private static Dictionary<string, string[]> BuildExpectedReferences()
    {
        var rules = new Dictionary<string, string[]>
        {
            [BuildingBlocks] = [],
            [PersistenceAbstractions] = [BuildingBlocks],
            [PersistenceMariaDb] = [PersistenceAbstractions],
            [Markup] = [],
            [Ai] = [],
        };

        var shellRefs = new List<string> { PersistenceMariaDb };
        foreach (var module in Modules)
        {
            var prefix = $"ContentFactory.{module}";
            rules[$"{prefix}.Domain"] = [BuildingBlocks];
            rules[$"{prefix}.Application"] = [$"{prefix}.Domain"];
            rules[$"{prefix}.Infrastructure"] = [$"{prefix}.Application", PersistenceAbstractions];
            shellRefs.Add($"{prefix}.Application");
            shellRefs.Add($"{prefix}.Infrastructure");
        }

        // Các module có gọi AI.
        rules["ContentFactory.Keywords.Application"] = [.. rules["ContentFactory.Keywords.Application"], Ai];

        rules["ContentFactory.Campaigns.Application"] = [.. rules["ContentFactory.Campaigns.Application"], Ai];
        rules["ContentFactory.ContentGeneration.Application"] = [.. rules["ContentFactory.ContentGeneration.Application"], Ai];
        rules["ContentFactory.WritingStyles.Application"] = [.. rules["ContentFactory.WritingStyles.Application"], Ai];
        rules["ContentFactory.BusinessFacts.Application"] = [.. rules["ContentFactory.BusinessFacts.Application"], Ai];
        rules["ContentFactory.WritingStyles.Infrastructure"] = [.. rules["ContentFactory.WritingStyles.Infrastructure"], Markup];

        rules[Shell] = [.. shellRefs];
        return rules;
    }

    private static Dictionary<string, XDocument> LoadProjects()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "ContentFactory.sln")))
        {
            root = root.Parent;
        }

        if (root is null)
        {
            throw new InvalidOperationException("ContentFactory.sln not found above the test output directory.");
        }

        var testsDir = Path.Combine(root.FullName, "tests") + Path.DirectorySeparatorChar;

        return Directory.EnumerateFiles(root.FullName, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.StartsWith(testsDir, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!, path => XDocument.Load(path));
    }
}
