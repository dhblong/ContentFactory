using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class DatabaseSettingsView : UserControl
{
    private DatabaseSettingsViewModel? _viewModel;

    public DatabaseSettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as DatabaseSettingsViewModel);
    }

    // PasswordBox.Password cannot be bound; keep it in step with the view model by hand.
    private void Attach(DatabaseSettingsViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = viewModel;
        PasswordBox.Password = viewModel?.Password ?? string.Empty;
        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DatabaseSettingsViewModel.ShowPassword) && _viewModel is { ShowPassword: false })
        {
            PasswordBox.Password = _viewModel.Password;
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null && _viewModel.Password != PasswordBox.Password)
        {
            _viewModel.Password = PasswordBox.Password;
        }
    }
}
