using System.Windows;
using System.Windows.Threading;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>One STA thread that owns the App and its resources for every XAML test.</summary>
internal static class WpfUiThread
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    public static void Run(Action action) => Ui.Value.Invoke(action);

    /// <summary>Waits on the UI thread while still running its queue, so work that returns to that thread can finish.</summary>
    public static void Wait(Task task)
    {
        var frame = new DispatcherFrame();
        _ = task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
        Dispatcher.PushFrame(frame);
        task.GetAwaiter().GetResult();
    }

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
