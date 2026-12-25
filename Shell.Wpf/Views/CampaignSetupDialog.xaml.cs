using System.Windows;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class CampaignSetupDialog : Window
{
    public CampaignSetupDialog(CampaignSetupViewModel setup)
    {
        InitializeComponent();
        DataContext = setup;
    }

    private void OnCreate(object sender, RoutedEventArgs e) => DialogResult = true;
}
