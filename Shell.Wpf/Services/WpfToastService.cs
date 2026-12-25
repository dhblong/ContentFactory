using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ContentFactory.Shell.Wpf.Services;

public sealed partial class WpfToastService : ObservableObject
{
    [ObservableProperty]
    public partial string? Message { get; private set; }

    public void ShowError(string message)
    {
        var dispatcher = (Application.Current ?? throw new InvalidOperationException("WPF application is not initialized.")).Dispatcher;
        if (dispatcher.CheckAccess())
        {
            SetMessage(message);
        }
        else
        {
            dispatcher.BeginInvoke(new Action(() => SetMessage(message)));
        }
    }

    private void SetMessage(string message)
    {
        Message = null;
        Message = message;
    }
}
