using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Domain;

/// <summary>Connection details for the application database. The password is kept exactly as typed.</summary>
public sealed class DatabaseSettings
{
    public const int DefaultPort = 3306;
    public const int MinPort = 1;
    public const int MaxPort = 65535;

    private DatabaseSettings(string server, int port, string database, string userName, string password)
    {
        Server = server;
        Port = port;
        Database = database;
        UserName = userName;
        Password = password;
    }

    public string Server { get; }

    public int Port { get; }

    public string Database { get; }

    public string UserName { get; }

    public string Password { get; }

    public static Result<DatabaseSettings> Create(string? server, int port, string? database, string? userName, string? password)
    {
        server = server?.Trim();
        database = database?.Trim();
        userName = userName?.Trim();

        if (string.IsNullOrEmpty(server))
        {
            return Result.Failure<DatabaseSettings>(SettingsErrors.ServerRequired);
        }

        if (port is < MinPort or > MaxPort)
        {
            return Result.Failure<DatabaseSettings>(SettingsErrors.PortOutOfRange);
        }

        if (string.IsNullOrEmpty(database))
        {
            return Result.Failure<DatabaseSettings>(SettingsErrors.DatabaseRequired);
        }

        if (string.IsNullOrEmpty(userName))
        {
            return Result.Failure<DatabaseSettings>(SettingsErrors.UserNameRequired);
        }

        return Result.Success(new DatabaseSettings(server, port, database, userName, password ?? string.Empty));
    }
}
