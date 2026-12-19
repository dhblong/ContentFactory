using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Persistence.Abstractions;
using ContentFactory.Shell.Wpf.Startup;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class DatabaseStartupTests
{
    private readonly FakeSettingsService _settings = new();

    [Fact]
    public void Not_configured_points_to_the_settings_window()
    {
        var status = Start(ScriptedMigrator.NotConfigured);

        Assert.Equal(DatabaseState.NotConfigured, status.State);
        Assert.Contains("Mở Cài đặt", status.Message);
        Assert.DoesNotContain("user-secrets", status.Message);
    }

    [Fact]
    public void Unreadable_config_file_is_mentioned()
    {
        _settings.FileProblem = "Không đọc được config.xml: Root element is missing.";

        var status = Start(ScriptedMigrator.NotConfigured);

        Assert.Contains("Không đọc được config.xml: Root element is missing.", status.Message);
    }

    [Fact]
    public void Migration_failure_reports_failed_with_reason()
    {
        var status = Start(Result.Failure(new Error("Database.MigrationFailed", "Unable to connect to any of the specified MySQL hosts.")));

        Assert.Equal(DatabaseState.Failed, status.State);
        Assert.StartsWith("Không kết nối/cập nhật được cơ sở dữ liệu:", status.Message);
        Assert.Contains("Unable to connect", status.Message);
    }

    [Fact]
    public void Successful_migration_reports_ready()
    {
        var status = Start(Result.Success());

        Assert.Equal(DatabaseState.Ready, status.State);
    }

    private DatabaseStatus Start(Result result) => new DatabaseStartup(new ScriptedMigrator(result), _settings).Initialize();
}
