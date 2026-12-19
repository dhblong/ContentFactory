using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>An observable list that can swap all its rows with a single Reset notification.</summary>
public sealed class RowCollection : ObservableCollection<CrawledRowViewModel>
{
    public void ReplaceAll(IEnumerable<CrawledRowViewModel> rows)
    {
        Items.Clear();
        foreach (var row in rows)
        {
            Items.Add(row);
        }

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
