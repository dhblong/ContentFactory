using System.Xml.Linq;

namespace ContentFactory.ArchitectureTests;

public sealed class DependencyRulesTests
{
    private const string BuildingBlocks = "ContentFactory.BuildingBlocks";
    private const string PersistenceAbstractions = "ContentFactory.Persistence.Abstractions";
    private const string PersistenceMariaDb = "ContentFactory.Persistence.MariaDb";
    private const string Markup = "ContentFactory.Markup";
    private const string Shell = "Shell.Wpf";

    private static readonly string[] Modules = ["Campaigns", "PromptEngine", "ContentGeneration", "PublishingExport", "Settings"];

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

    private static Dictionary<string, string[]> BuildExpectedReferences()
    {
        var rules = new Dictionary<string, string[]>
        {
            [BuildingBlocks] = [],
            [PersistenceAbstractions] = [BuildingBlocks],
            [PersistenceMariaDb] = [PersistenceAbstractions],
            [Markup] = [],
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
