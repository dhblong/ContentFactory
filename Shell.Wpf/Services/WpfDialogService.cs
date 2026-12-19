using System.Windows;
using Microsoft.Win32;

namespace ContentFactory.Shell.Wpf.Services;

public sealed class WpfDialogService : IDialogService
{
    private const string Caption = "ContentFactory";

    public bool Confirm(string message) =>
        MessageBox.Show(message, Caption, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowError(string message) =>
        MessageBox.Show(message, Caption, MessageBoxButton.OK, MessageBoxImage.Error);

    public string? PickTextFile()
    {
        var dialog = new OpenFileDialog { Filter = "Tệp văn bản (*.txt)|*.txt", CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickGoogleOAuthClientFile()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Google OAuth client JSON (*.json)|*.json|Tất cả tệp (*.*)|*.*",
            CheckFileExists = true,
            Title = "Chọn OAuth client JSON loại Desktop app",
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickSaveCsvFile(string suggestedName)
    {
        var dialog = new SaveFileDialog { Filter = "Tệp CSV (*.csv)|*.csv", FileName = suggestedName, DefaultExt = ".csv", OverwritePrompt = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
