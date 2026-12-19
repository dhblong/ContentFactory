using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Persistence.Abstractions;

public interface IDatabaseConnectionTester
{
    /// <summary>Opens and closes one connection; the failure message is the provider's.</summary>
    Task<Result> TestAsync(DatabaseEndpoint endpoint, CancellationToken cancellationToken);
}
