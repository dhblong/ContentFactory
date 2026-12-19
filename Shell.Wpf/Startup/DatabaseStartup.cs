using ContentFactory.Persistence.Abstractions;
using ContentFactory.Settings.Application;

namespace ContentFactory.Shell.Wpf.Startup;

public enum DatabaseState
{
    NotConfigured,
    Ready,
    Failed,
}

public sealed record DatabaseStatus(DatabaseState State, string Message);

public sealed class DatabaseStartup(IDatabaseMigrator migrator, ISettingsService settings)
{
    private const string NotConfiguredMessage =
        "Chưa cấu hình cơ sở dữ liệu. Bấm \"Mở Cài đặt\" để nhập thông tin kết nối.";

    public DatabaseStatus Initialize()
    {
        var migrated = migrator.Migrate();
        var status = migrated.IsSuccess
            ? new DatabaseStatus(DatabaseState.Ready, string.Empty)
            : migrated.Error.Code == PersistenceErrors.NotConfiguredCode
                ? new DatabaseStatus(DatabaseState.NotConfigured, NotConfiguredMessage)
                : new DatabaseStatus(DatabaseState.Failed, $"Không kết nối/cập nhật được cơ sở dữ liệu: {migrated.Error.Message}");

        return settings.FileProblem is { } problem && status.State != DatabaseState.Ready
            ? status with { Message = $"{status.Message}\n{problem}" }
            : status;
    }
}
