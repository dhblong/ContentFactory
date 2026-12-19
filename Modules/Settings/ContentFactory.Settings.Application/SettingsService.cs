using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Application;

public sealed class SettingsService(ISettingsStore store, IDatabaseConnectionChecker checker) : ISettingsService
{
    public string? FileProblem => store.LoadError;

    public DatabaseSettingsDto GetDatabase() => store.ReadDatabase();

    public async Task<Result> TestDatabaseAsync(DatabaseSettingsDto input, CancellationToken cancellationToken)
    {
        var settings = Validate(input);
        return settings.IsFailure ? settings : await checker.CheckAsync(settings.Value, cancellationToken);
    }

    public Result SaveDatabase(DatabaseSettingsDto input)
    {
        var settings = Validate(input);
        return settings.IsFailure ? settings : store.SaveDatabase(settings.Value);
    }

    private static Result<DatabaseSettings> Validate(DatabaseSettingsDto input) =>
        DatabaseSettings.Create(input.Server, input.Port, input.Database, input.UserName, input.Password);
}
