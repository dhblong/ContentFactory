using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Services;

public interface IDialogService
{
    bool Confirm(string message);

    /// <summary>Hỏi văn phong và hồ sơ cho chiến dịch mới; trả về false khi người dùng hủy.</summary>
    bool AskCampaignSetup(CampaignSetupViewModel setup);

    void ShowError(string message);

    /// <summary>Returns the chosen .txt path, or null when the user cancels.</summary>
    string? PickTextFile();

    /// <summary>Chọn tệp từ khóa .txt hoặc .csv.</summary>
    string? PickKeywordFile();

    /// <summary>Chọn tệp bài mẫu .txt, .md, .html hoặc .docx.</summary>
    string? PickArticleFile();

    /// <summary>Returns the chosen Google OAuth Desktop client JSON path, or null when the user cancels.</summary>
    string? PickGoogleOAuthClientFile();

    /// <summary>Returns the path to save a .csv file to, or null when the user cancels.</summary>
    string? PickFolder();

    /// <summary>Chép vào bộ nhớ tạm; tự báo lỗi và trả về false khi không chép được.</summary>
    bool CopyText(string text);

    string? PickSaveCsvFile(string suggestedName);
}
