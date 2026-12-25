using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Chiến dịch đang mở, gồm cả thay đổi chưa lưu trên form.</summary>
public sealed record PromptSource(Guid CampaignId, CampaignDetailsInput Details, IReadOnlyList<TopicItemViewModel> Articles);

public sealed record PromptItemViewModel(string Label, string FileName, string Text)
{
    public TopicItemViewModel? Article { get; init; }

    public ArticleFacts? Facts { get; init; }
}

/// <summary>Tab Prompt: ghép prompt của mọi bài để xem, chép hoặc xuất ra tệp. Không gọi AI, không lưu prompt.</summary>
public sealed partial class ArticlePromptsViewModel(
    ArticlePromptComposer composer, IDialogService dialogs, Func<PromptSource?> source, PromptFactsViewModel facts) : ObservableObject
{
    private int _refresh;
    private ProfileFacts? _profile;

    public PromptFactsViewModel Facts { get; } = facts;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems), nameof(IsEmpty), nameof(CountText))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial IReadOnlyList<PromptItemViewModel> Items { get; private set; } = [];

    public bool HasItems => Items.Count > 0;

    public bool IsEmpty => !HasItems;

    public string CountText => string.Create(KeywordRowViewModel.Vietnamese, $"{Items.Count:N0} prompt");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyCommand))]
    public partial PromptItemViewModel? Selected { get; set; }

    partial void OnSelectedChanged(PromptItemViewModel? value) => Facts.Show(_profile, value?.Article, value?.Facts);

    /// <summary>Lỗi hoặc điều cần biết về bộ prompt đang hiện.</summary>
    [ObservableProperty]
    public partial string? Warning { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    public async Task RefreshAsync()
    {
        var refresh = ++_refresh;
        Notice = null;
        if (source() is not { } campaign)
        {
            Show([], null, null);
            return;
        }

        var composed = await composer.ComposeAsync(campaign);
        if (refresh == _refresh)
        {
            Show([.. composed.Items.Select(p => new PromptItemViewModel(p.Label, p.FileName + ".txt", p.FullText) { Article = p.Article, Facts = p.Facts })], composed.Error ?? composed.Warning, composed.Profile);
        }
    }

    private void Show(IReadOnlyList<PromptItemViewModel> items, string? warning, ProfileFacts? profile)
    {
        _profile = profile;
        var selected = Selected?.FileName;
        Items = items;
        Selected = items.FirstOrDefault(i => i.FileName == selected) ?? (items.Count > 0 ? items[0] : null);
        Facts.Show(_profile, Selected?.Article, Selected?.Facts);
        Warning = warning;
    }

    private bool CanCopy() => Selected is not null;

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy()
    {
        if (dialogs.CopyText(Selected!.Text))
        {
            Notice = "Đã chép prompt.";
        }
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private async Task ExportAsync()
    {
        Notice = await FolderExport.WriteAsync(dialogs, [.. Items.Select(i => (i.FileName, (Func<string>)(() => i.Text)))]) ?? Notice;
    }
}
