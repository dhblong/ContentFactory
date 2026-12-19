using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Settings.Application.Contracts;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

public sealed class DatabaseSettingsViewModelTests
{
    private readonly FakeSettingsService _service = new();

    [Fact]
    public void Loads_stored_values()
    {
        var vm = new DatabaseSettingsViewModel(_service);

        Assert.Equal("localhost", vm.Server);
        Assert.Equal("3306", vm.Port);
        Assert.Equal("cf", vm.Database);
        Assert.Equal("root", vm.UserName);
        Assert.Equal("pw", vm.Password);
        Assert.Null(vm.FileProblem);
    }

    [Fact]
    public void Shows_file_problem()
    {
        _service.FileProblem = "Không đọc được config.xml: lỗi";

        Assert.Equal("Không đọc được config.xml: lỗi", new DatabaseSettingsViewModel(_service).FileProblem);
    }

    [Fact]
    public async Task Successful_test_reports_success_with_entered_values()
    {
        var vm = Edited();

        await vm.TestCommand.ExecuteAsync(null);

        Assert.Equal(new DatabaseSettingsDto("db", 3307, "x", "u", "p;w"), Assert.Single(_service.Tested));
        Assert.Equal("Kết nối thành công.", vm.StatusMessage);
        Assert.False(vm.IsStatusError);
        Assert.Empty(_service.Saved);
    }

    [Fact]
    public async Task Failed_test_reports_the_reason()
    {
        _service.TestResult = Result.Failure(new Error("Database.ConnectionFailed", "Unknown database 'x'"));
        var vm = Edited();

        await vm.TestCommand.ExecuteAsync(null);

        Assert.Equal("Không kết nối được: Unknown database 'x'", vm.StatusMessage);
        Assert.True(vm.IsStatusError);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("3306.5")]
    public async Task Non_numeric_port_is_reported_without_calling_the_service(string port)
    {
        var vm = Edited();
        vm.Port = port;

        await vm.TestCommand.ExecuteAsync(null);
        vm.SaveCommand.Execute(null);

        Assert.Equal("Cổng phải là số.", vm.StatusMessage);
        Assert.True(vm.IsStatusError);
        Assert.Empty(_service.Tested);
        Assert.Empty(_service.Saved);
    }

    [Fact]
    public void Successful_save_stores_values_and_requests_close()
    {
        var vm = Edited();
        var saved = 0;
        vm.Saved += (_, _) => saved++;

        vm.SaveCommand.Execute(null);

        Assert.Equal(new DatabaseSettingsDto("db", 3307, "x", "u", "p;w"), Assert.Single(_service.Saved));
        Assert.Equal(1, saved);
    }

    [Fact]
    public void Rejected_save_shows_the_error_and_stays_open()
    {
        _service.SaveResult = Result.Failure(new Error("Settings.ServerRequired", "Máy chủ là bắt buộc."));
        var vm = Edited();
        var saved = 0;
        vm.Saved += (_, _) => saved++;

        vm.SaveCommand.Execute(null);

        Assert.Equal("Máy chủ là bắt buộc.", vm.StatusMessage);
        Assert.True(vm.IsStatusError);
        Assert.Equal(0, saved);
    }

    private DatabaseSettingsViewModel Edited() => new(_service)
    {
        Server = "db",
        Port = " 3307 ",
        Database = "x",
        UserName = "u",
        Password = "p;w",
    };
}
