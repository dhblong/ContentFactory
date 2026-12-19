using System.Windows.Controls;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class CrawlerView : UserControl
{
    public CrawlerView()
    {
        InitializeComponent();
    }

    // DataGrid.SelectedItems cannot be bound; hand the multi-selection to the view model.
    private void OnResultsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is CrawlerViewModel crawler)
        {
            crawler.SetSelectedRows([.. ResultsGrid.SelectedItems.OfType<CrawledRowViewModel>()]);
        }
    }
}
