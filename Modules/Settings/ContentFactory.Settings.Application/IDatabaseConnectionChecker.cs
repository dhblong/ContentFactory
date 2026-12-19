using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Application;

public interface IDatabaseConnectionChecker
{
    Task<Result> CheckAsync(DatabaseSettings settings, CancellationToken cancellationToken);
}
