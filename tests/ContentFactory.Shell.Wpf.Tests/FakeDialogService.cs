using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Tests;

internal sealed class FakeDialogService : IDialogService
{
    public bool ConfirmAnswer { get; set; } = true;

    public string? FileToPick { get; set; }

    public string? KeywordFileToPick { get; set; }

    public string? GoogleOAuthClientFileToPick { get; set; }

    public string? SaveFileToPick { get; set; }

    public string? LastSuggestedName { get; private set; }

    public List<string> Confirmations { get; } = [];

    public List<string> Errors { get; } = [];

    public bool Confirm(string message)
    {
        Confirmations.Add(message);
        return ConfirmAnswer;
    }

    public CampaignSetupViewModel? LastSetup { get; private set; }

    public bool AskCampaignSetup(CampaignSetupViewModel setup)
    {
        LastSetup = setup;
        return ConfirmAnswer;
    }

    public void ShowError(string message) => Errors.Add(message);

    public string? PickTextFile() => FileToPick;

    public string? ArticleFileToPick { get; set; }

    public string? PickArticleFile() => ArticleFileToPick;

    public string? PickKeywordFile() => KeywordFileToPick;

    public string? PickGoogleOAuthClientFile() => GoogleOAuthClientFileToPick;

    public string? FolderToPick { get; set; }

    public string? CopiedText { get; private set; }

    public string? PickFolder() => FolderToPick;

    public bool CopyText(string text)
    {
        CopiedText = text;
        return true;
    }

    public string? PickSaveCsvFile(string suggestedName)
    {
        LastSuggestedName = suggestedName;
        return SaveFileToPick;
    }
}
