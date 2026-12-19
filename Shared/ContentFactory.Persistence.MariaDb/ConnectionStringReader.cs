using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace ContentFactory.Persistence.MariaDb;

internal static class ConnectionStringReader
{
    private const uint DefaultPort = 3306;

    public const string MissingMessage =
        "Chưa cấu hình cơ sở dữ liệu: nhập thông tin trong Cài đặt → Cấu hình MariaDB " +
        $"(hoặc đặt 'ConnectionStrings:{PersistenceConfiguration.ConnectionStringName}').";

    /// <summary>An explicit connection string (environment, tests) wins; otherwise the Database section from config.xml.</summary>
    public static bool TryRead(IConfiguration configuration, [NotNullWhen(true)] out string? connectionString)
    {
        connectionString = configuration.GetConnectionString(PersistenceConfiguration.ConnectionStringName);
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            return true;
        }

        var section = configuration.GetSection(DatabaseSettingsKeys.Section);
        var server = section[DatabaseSettingsKeys.Server];
        if (string.IsNullOrWhiteSpace(server))
        {
            connectionString = null;
            return false;
        }

        connectionString = Build(new DatabaseEndpoint(
            server,
            uint.TryParse(section[DatabaseSettingsKeys.Port], NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) ? (int)port : (int)DefaultPort,
            section[DatabaseSettingsKeys.Database] ?? string.Empty,
            section[DatabaseSettingsKeys.UserName] ?? string.Empty,
            section[DatabaseSettingsKeys.Password] ?? string.Empty));
        return true;
    }

    // The builder quotes values, so passwords containing ';' or quotes stay intact.
    public static string Build(DatabaseEndpoint endpoint, uint? connectTimeoutSeconds = null)
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = endpoint.Server,
            Port = (uint)endpoint.Port,
            Database = endpoint.Database,
            UserID = endpoint.UserName,
            Password = endpoint.Password,
        };

        if (connectTimeoutSeconds is { } timeout)
        {
            builder.ConnectionTimeout = timeout;
            builder.Pooling = false;
        }

        return builder.ConnectionString;
    }
}
