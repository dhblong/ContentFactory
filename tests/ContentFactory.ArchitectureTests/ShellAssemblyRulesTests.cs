using System.Reflection;

namespace ContentFactory.ArchitectureTests;

public sealed class ShellAssemblyRulesTests
{
    private static readonly string[] ForbiddenPrefixes = ["MySqlConnector", "Dapper", "DbUp", "dbup"];

    [Fact]
    public void Shell_code_does_not_use_domain_or_database_driver_assemblies()
    {
        var shellPath = Path.Combine(AppContext.BaseDirectory, "ContentFactory.Shell.Wpf.dll");
        var references = Assembly.LoadFile(shellPath).GetReferencedAssemblies().Select(a => a.Name!);

        var offenders = references.Where(name =>
            name.EndsWith(".Domain", StringComparison.Ordinal) ||
            ForbiddenPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)));

        Assert.Empty(offenders);
    }
}
