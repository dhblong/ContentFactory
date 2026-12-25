using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class KeywordImportPanel : UserControl
{
    public KeywordImportPanel()
    {
        InitializeComponent();
        // Mở panel thì đưa con trỏ vào ô đầu tiên, để Esc và Ctrl+Enter dùng được ngay.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true)
            {
                Dispatcher.BeginInvoke(() => MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));
            }
        };
    }

    private void OnManualDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnManualDrop(object sender, DragEventArgs e)
    {
        if (DataContext is not KeywordImportViewModel import || e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return;
        }

        e.Handled = true;
        foreach (var file in files.Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)))
        {
            await import.ImportFileAsync(file);
        }
    }
}
