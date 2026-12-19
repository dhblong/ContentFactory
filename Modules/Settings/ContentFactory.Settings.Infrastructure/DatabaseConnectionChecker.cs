using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Infrastructure;

internal sealed class DatabaseConnectionChecker(IDatabaseConnectionTester tester) : IDatabaseConnectionChecker
{
    public Task<Result> CheckAsync(DatabaseSettings settings, CancellationToken cancellationToken) =>
        tester.TestAsync(
            new DatabaseEndpoint(settings.Server, settings.Port, settings.Database, settings.UserName, settings.Password),
            cancellationToken);
}
