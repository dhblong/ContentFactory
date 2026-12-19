using System.Windows;
using System.Windows.Threading;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>One STA thread that owns the App and its resources for every XAML test.</summary>
internal static class WpfUiThread
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    public static void Run(Action action) => Ui.Value.Invoke(action);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            // The App builds its host only in OnStartup, so creating it here loads resources only.
            var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }
}
