using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using MySqlConnector;

namespace ContentFactory.Persistence.MariaDb;

internal sealed class MySqlConnectionTester : IDatabaseConnectionTester
{
    private const uint ConnectTimeoutSeconds = 5;

    public async Task<Result> TestAsync(DatabaseEndpoint endpoint, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = new MySqlConnection(ConnectionStringReader.Build(endpoint, ConnectTimeoutSeconds));
            await connection.OpenAsync(cancellationToken);
            return Result.Success();
        }
        catch (Exception ex) when (ex is MySqlException or InvalidOperationException or ArgumentException)
        {
            return Result.Failure(new Error("Database.ConnectionFailed", ex.Message));
        }
    }
}
