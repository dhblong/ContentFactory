using CommunityToolkit.Mvvm.ComponentModel;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>The settings page: database and AI tabs, read fresh from config.xml each time it opens.</summary>
public sealed partial class SettingsViewModel(DatabaseSettingsViewModel database, AiSettingsViewModel ai, GoogleServicesSettingsViewModel? googleServices = null) : ObservableObject
{
    public const int DatabaseTab = 0;
    public const int AiTab = 1;
    public const int GoogleServicesTab = 2;

    public DatabaseSettingsViewModel Database { get; } = database;

    public AiSettingsViewModel Ai { get; } = ai;

    public GoogleServicesSettingsViewModel? GoogleServices { get; } = googleServices;

    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    /// <summary>App đang bị khóa vì chưa có cơ sở dữ liệu: chỉ mở được tab Cơ sở dữ liệu.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenOtherTabs))]
    public partial bool IsDatabaseOnly { get; set; }

    public bool CanOpenOtherTabs => !IsDatabaseOnly;

    partial void OnIsDatabaseOnlyChanged(bool value)
    {
        if (value)
        {
            SelectedTab = DatabaseTab;
        }
    }

    partial void OnSelectedTabChanged(int value)
    {
        if (IsDatabaseOnly && value != DatabaseTab)
        {
            SelectedTab = DatabaseTab;
        }
    }
}
