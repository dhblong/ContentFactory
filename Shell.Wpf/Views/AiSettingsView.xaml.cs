using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class AiSettingsView : UserControl
{
    private AiSettingsViewModel? _viewModel;
    private AiProviderItemViewModel? _shown;
    private bool _syncing;

    public AiSettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as AiSettingsViewModel);
    }

    private void Attach(AiSettingsViewModel? viewModel)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }

        _viewModel = viewModel;
        if (viewModel is not null)
        {
            viewModel.PropertyChanged += OnViewModelChanged;
        }

        Show(viewModel?.Selected);
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AiSettingsViewModel.Selected))
        {
            Show(_viewModel?.Selected);
        }
    }

    // PasswordBox.Password cannot be bound; copy the selected entry's key in and out by hand.
    private void Show(AiProviderItemViewModel? item)
    {
        if (_shown is not null)
        {
            _shown.PropertyChanged -= OnItemChanged;
        }

        _shown = item;
        if (item is not null)
        {
            item.PropertyChanged += OnItemChanged;
        }

        CopyKeyToBox();
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AiProviderItemViewModel.ShowApiKey) && _shown is { ShowApiKey: false })
        {
            CopyKeyToBox();
        }
    }

    private void CopyKeyToBox()
    {
        _syncing = true;
        ApiKeyBox.Password = _shown?.ApiKey ?? string.Empty;
        _syncing = false;
    }

    private void OnApiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (!_syncing && _shown is not null)
        {
            _shown.ApiKey = ApiKeyBox.Password;
        }
    }
}
