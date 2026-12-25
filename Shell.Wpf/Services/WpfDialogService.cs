using System.Windows;
using Microsoft.Win32;
using ContentFactory.Shell.Wpf.ViewModels;
using ContentFactory.Shell.Wpf.Views;

namespace ContentFactory.Shell.Wpf.Services;

public sealed class WpfDialogService : IDialogService
{
    private readonly WpfToastService _toasts;

    public WpfDialogService(WpfToastService toasts)
    {
        _toasts = toasts;
    }

    public bool Confirm(string message) => ShowDialog(new ConfirmDialog(message));

    public bool AskCampaignSetup(CampaignSetupViewModel setup) => ShowDialog(new CampaignSetupDialog(setup));

    private static bool ShowDialog(Window dialog)
    {
        if (Application.Current?.MainWindow is { IsVisible: true } owner)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true;
    }

    public void ShowError(string message) => _toasts.ShowError(message);

    public string? PickTextFile()
    {
        var dialog = new OpenFileDialog { Filter = "Tệp văn bản (*.txt)|*.txt", CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickKeywordFile()
    {
        var dialog = new OpenFileDialog { Filter = "Tệp từ khóa (*.txt;*.csv)|*.txt;*.csv", CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickArticleFile()
    {
        var dialog = new OpenFileDialog { Filter = "Bài viết (*.txt;*.md;*.html;*.htm;*.docx)|*.txt;*.md;*.html;*.htm;*.docx", CheckFileExists = true };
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

    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục để lưu prompt" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public bool CopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            return true;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            ShowError("Chưa chép được vì ứng dụng khác đang dùng bộ nhớ tạm. Hãy thử lại.");
            return false;
        }
    }

    public string? PickSaveCsvFile(string suggestedName)
    {
        var dialog = new SaveFileDialog { Filter = "Tệp CSV (*.csv)|*.csv", FileName = suggestedName, DefaultExt = ".csv", OverwritePrompt = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
