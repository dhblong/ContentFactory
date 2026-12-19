using System.Windows;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
