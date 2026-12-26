using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel) : this(viewModel, null, null)
    {
    }

    private readonly IDialogService? _dialogs;
    private bool _closeAllowed;

    public MainWindow(MainViewModel viewModel, WpfToastService? toastService, IDialogService? dialogs = null, AiActivityIndicator? activity = null)
    {
        _dialogs = dialogs;
        InitializeComponent();
        DataContext = viewModel;
        GlobalToast.DataContext = toastService;
        AiActivity.DataContext = activity;
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void OnToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(this);
        }
        else
        {
            SystemCommands.MaximizeWindow(this);
        }
    }

    private void OnCloseWindow(object sender, RoutedEventArgs e) => Close();

    /// <summary>Đang viết bài hoặc còn phần chưa lưu: hoãn việc đóng để hỏi, và chờ bài dở về trạng thái chờ.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closeAllowed || _dialogs is null || DataContext is not MainViewModel main
            || (main.Campaigns.Editor.Written is { IsRunning: false, HasUnsavedEdit: false } && !main.PromptTemplates.IsDirty))
        {
            return;
        }

        e.Cancel = true;
        // Không được gọi Close khi sự kiện đóng này còn đang chạy.
        await Dispatcher.Yield();
        if (await main.PrepareToCloseAsync(_dialogs))
        {
            _closeAllowed = true;
            Close();
        }
    }
}
