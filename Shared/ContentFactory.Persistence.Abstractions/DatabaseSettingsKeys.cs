namespace ContentFactory.Persistence.Abstractions;

/// <summary>Configuration keys of the database section (stored in config.xml).</summary>
public static class DatabaseSettingsKeys
{
    public const string Section = "Database";
    public const string Server = "Server";
    public const string Port = "Port";
    public const string Database = "Database";
    public const string UserName = "UserName";
    public const string Password = "Password";

    public static string Path(string key) => $"{Section}:{key}";
}
