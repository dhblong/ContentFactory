using System.Windows;
using System.Windows.Threading;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ContentFactory.Shell.Wpf;

public partial class App : Application
{
    private IHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _host = ShellHost.CreateBuilder(e.Args).Build();
        _host.Start();

        var services = _host.Services;
        DispatcherUnhandledException += (_, args) => OnUnhandled(services.GetRequiredService<IDialogService>(), args);

        var main = services.GetRequiredService<MainViewModel>();
        var window = services.GetRequiredService<MainWindow>();
        window.Loaded += async (_, _) => await main.InitializeAsync();
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            ShellHost.Stop(_host);
        }

        base.OnExit(e);
    }

    // A dropped database connection must not close the app with unsaved input.
    private static void OnUnhandled(IDialogService dialogs, DispatcherUnhandledExceptionEventArgs args)
    {
        dialogs.ShowError($"Đã xảy ra lỗi: {args.Exception.Message}");
        args.Handled = true;
    }
}
