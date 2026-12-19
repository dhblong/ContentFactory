using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Application;

public interface ISettingsStore
{
    /// <summary>Why the settings file could not be read, if it could not.</summary>
    string? LoadError { get; }

    /// <summary>Stored values as-is; unset fields are empty and an unset or unreadable port is the default.</summary>
    DatabaseSettingsDto ReadDatabase();

    Result SaveDatabase(DatabaseSettings settings);
}
