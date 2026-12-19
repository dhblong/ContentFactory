using System.Reflection;

namespace ContentFactory.Persistence.Abstractions;

/// <summary>An assembly whose embedded .sql files are migration scripts. Each module registers its own.</summary>
public sealed record MigrationScriptSource(Assembly Assembly);
