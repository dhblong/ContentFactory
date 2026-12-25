using System.Windows;

namespace ContentFactory.Shell.Wpf.Views;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string message)
    {
        InitializeComponent();
        Message = message;
        DataContext = this;
    }

    public string Message { get; }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
