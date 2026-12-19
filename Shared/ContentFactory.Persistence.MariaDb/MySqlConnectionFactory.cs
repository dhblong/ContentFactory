using System.Data.Common;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace ContentFactory.Persistence.MariaDb;

internal sealed class MySqlConnectionFactory(IConfiguration configuration) : IDbConnectionFactory
{
    public async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        if (!ConnectionStringReader.TryRead(configuration, out var connectionString))
        {
            throw new InvalidOperationException(ConnectionStringReader.MissingMessage);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var connection = new MySqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
