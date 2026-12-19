using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.Tests;

internal sealed class FakeSettingsService : ISettingsService
{
    public DatabaseSettingsDto Stored { get; set; } = new("localhost", 3306, "cf", "root", "pw");

    public string? FileProblem { get; set; }

    public Result TestResult { get; set; } = Result.Success();

    public Result SaveResult { get; set; } = Result.Success();

    public List<DatabaseSettingsDto> Tested { get; } = [];

    public List<DatabaseSettingsDto> Saved { get; } = [];

    public DatabaseSettingsDto GetDatabase() => Stored;

    public Task<Result> TestDatabaseAsync(DatabaseSettingsDto input, CancellationToken cancellationToken)
    {
        Tested.Add(input);
        return Task.FromResult(TestResult);
    }

    public Result SaveDatabase(DatabaseSettingsDto input)
    {
        Saved.Add(input);
        if (SaveResult.IsSuccess)
        {
            Stored = input;
        }

        return SaveResult;
    }
}
