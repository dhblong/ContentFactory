using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;

namespace ContentFactory.Settings.Tests;

internal sealed class RecordingConnectionTester(Result? result = null) : IDatabaseConnectionTester
{
    public List<DatabaseEndpoint> Calls { get; } = [];

    public Task<Result> TestAsync(DatabaseEndpoint endpoint, CancellationToken cancellationToken)
    {
        Calls.Add(endpoint);
        return Task.FromResult(result ?? Result.Success());
    }
}
