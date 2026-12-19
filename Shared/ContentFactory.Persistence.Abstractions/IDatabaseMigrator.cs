using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Persistence.Abstractions;

public interface IDatabaseMigrator
{
    Result Migrate();
}
