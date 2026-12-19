using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using DbUp;
using Microsoft.Extensions.Configuration;

namespace ContentFactory.Persistence.MariaDb;

internal sealed class DbUpDatabaseMigrator(IConfiguration configuration, IEnumerable<MigrationScriptSource> scripts) : IDatabaseMigrator
{
    public Result Migrate()
    {
        if (!ConnectionStringReader.TryRead(configuration, out var connectionString))
        {
            return Result.Failure(new Error(PersistenceErrors.NotConfiguredCode, ConnectionStringReader.MissingMessage));
        }

        try
        {
            var upgrade = DeployChanges.To
                .MySqlDatabase(connectionString)
                .WithScriptsEmbeddedInAssemblies([.. scripts.Select(s => s.Assembly).Distinct()])
                .LogToNowhere()
                .Build()
                .PerformUpgrade();

            return upgrade.Successful
                ? Result.Success()
                : Result.Failure(new Error("Database.MigrationFailed", upgrade.Error.Message));
        }
        catch (Exception ex)
        {
            return Result.Failure(new Error("Database.MigrationFailed", ex.Message));
        }
    }
}
