namespace ContentFactory.Shell.Wpf.Services;

public interface IDialogService
{
    bool Confirm(string message);

    void ShowError(string message);

    /// <summary>Returns the chosen .txt path, or null when the user cancels.</summary>
    string? PickTextFile();

    /// <summary>Returns the chosen Google OAuth Desktop client JSON path, or null when the user cancels.</summary>
    string? PickGoogleOAuthClientFile();

    /// <summary>Returns the path to save a .csv file to, or null when the user cancels.</summary>
    string? PickSaveCsvFile(string suggestedName);
}
