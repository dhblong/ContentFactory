using System.Globalization;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Infrastructure;

internal sealed class XmlSettingsStore(XmlSettingsFile file) : ISettingsStore
{
    public string? LoadError => file.LoadError;

    public DatabaseSettingsDto ReadDatabase()
    {
        var port = int.TryParse(Get(DatabaseSettingsKeys.Port), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : DatabaseSettings.DefaultPort;

        return new DatabaseSettingsDto(
            Get(DatabaseSettingsKeys.Server),
            port,
            Get(DatabaseSettingsKeys.Database),
            Get(DatabaseSettingsKeys.UserName),
            Get(DatabaseSettingsKeys.Password));
    }

    public Result SaveDatabase(DatabaseSettings settings) =>
        file.SaveSection(DatabaseSettingsKeys.Section, new Dictionary<string, string>
        {
            [DatabaseSettingsKeys.Server] = settings.Server,
            [DatabaseSettingsKeys.Port] = settings.Port.ToString(CultureInfo.InvariantCulture),
            [DatabaseSettingsKeys.Database] = settings.Database,
            [DatabaseSettingsKeys.UserName] = settings.UserName,
            [DatabaseSettingsKeys.Password] = settings.Password,
        });

    private string Get(string key) => file.Values.GetValueOrDefault(DatabaseSettingsKeys.Path(key)) ?? string.Empty;
}
