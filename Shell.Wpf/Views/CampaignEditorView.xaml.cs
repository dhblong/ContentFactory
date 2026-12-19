using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class CampaignEditorView : UserControl
{
    public CampaignEditorView()
    {
        InitializeComponent();
    }

    private CampaignEditorViewModel? Editor => DataContext as CampaignEditorViewModel;

    // Handled in the preview phase so the topics TextBox does not swallow file drops; plain text drags still reach it.
    // Any file drop is accepted: the view model imports the .txt files and explains what it skipped.
    private void OnTopicsDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            return;
        }

        e.Effects = Editor?.ImportFilesCommand.CanExecute(null) == true ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnTopicsDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files)
        {
            return;
        }

        e.Handled = true;
        if (Editor is { } editor && editor.ImportFilesCommand.CanExecute(files))
        {
            await editor.ImportFilesCommand.ExecuteAsync(files);
        }
    }

    // The toast is a polite live region: screen readers read each new status message.
    private void OnToastUpdated(object? sender, DataTransferEventArgs e)
    {
        if (Editor?.StatusMessage is not null)
        {
            UIElementAutomationPeer.CreatePeerForElement(ToastText).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
