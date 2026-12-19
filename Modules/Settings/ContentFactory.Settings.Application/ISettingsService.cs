using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Settings.Application;

public interface ISettingsService
{
    /// <summary>Why config.xml could not be read, if it could not; saving replaces it (a .bak copy is kept).</summary>
    string? FileProblem { get; }

    DatabaseSettingsDto GetDatabase();

    Task<Result> TestDatabaseAsync(DatabaseSettingsDto input, CancellationToken cancellationToken);

    Result SaveDatabase(DatabaseSettingsDto input);
}
