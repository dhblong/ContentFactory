using System.Collections.Specialized;
using System.Windows.Controls;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class KeywordsView : UserControl
{
    private KeywordsViewModel? _viewModel;

    public KeywordsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is KeywordsViewModel old)
            {
                old.PropertyChanged -= OnViewModelChanged;
                old.VisibleRows.CollectionChanged -= OnVisibleRowsChanged;
            }

            _viewModel = e.NewValue as KeywordsViewModel;
            if (_viewModel is { } current)
            {
                current.PropertyChanged += OnViewModelChanged;
                current.VisibleRows.CollectionChanged += OnVisibleRowsChanged;
            }

            UpdateSelectAllBox();
        };
    }

    // Sau khi thêm từ khóa: cuộn tới dòng mới đầu tiên để thấy ngay phần tô sáng.
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(KeywordsViewModel.ScrollTarget) && sender is KeywordsViewModel { ScrollTarget: { } row })
        {
            KeywordsGrid.ScrollIntoView(row);
        }
    }

    private void OnScrimClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is KeywordsViewModel keywords)
        {
            keywords.Import.RequestClose();
        }
    }

    // Ô "chọn tất cả" ở tiêu đề cột: tích = mọi dòng đang hiện được chọn, gạch = chọn một phần.
    private CheckBox? _selectAllBox;

    private void OnSelectAllLoaded(object sender, System.Windows.RoutedEventArgs e)
    {
        _selectAllBox = (CheckBox)sender;
        UpdateSelectAllBox();
    }

    private void OnSelectAllClicked(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_viewModel is not { } keywords || keywords.VisibleRows.Count == 0)
        {
            return;
        }

        var select = keywords.VisibleRows.Any(row => !row.IsBulkSelected);
        foreach (var row in keywords.VisibleRows)
        {
            row.IsBulkSelected = select;
        }

        keywords.SetSelectedRows([.. keywords.Rows.Where(row => row.IsBulkSelected)]);
        UpdateSelectAllBox();
    }

    private void OnBulkSelectionClicked(object sender, System.Windows.RoutedEventArgs e)
    {
        if (_viewModel is { } keywords)
        {
            keywords.SetSelectedRows([.. keywords.Rows.Where(row => row.IsBulkSelected)]);
        }

        UpdateSelectAllBox();
    }

    private void OnVisibleRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateSelectAllBox();

    private void UpdateSelectAllBox()
    {
        if (_selectAllBox is null || _viewModel is not { } keywords)
        {
            return;
        }

        var total = keywords.VisibleRows.Count;
        var selected = keywords.VisibleRows.Count(row => row.IsBulkSelected);
        _selectAllBox.IsChecked = selected == 0 ? false : selected >= total ? true : null;
    }
}
