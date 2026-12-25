using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed record PromptFactItem(Guid Id, string Label, string? State);

/// <summary>Tab Prompt: bài đang xem dùng mục nào của hồ sơ; ghim thêm hoặc bỏ mục cho riêng bài đó.</summary>
/// <param name="canEdit">Chỉ sửa được khi chiến dịch là Nháp.</param>
/// <param name="save">Lưu lựa chọn; tab Prompt tự ghép lại sau khi lưu.</param>
public sealed partial class PromptFactsViewModel(Func<bool> canEdit, Func<Guid, TopicFactsDto, Task<bool>> save) : ObservableObject
{
    private TopicItemViewModel? _article;

    [ObservableProperty]
    public partial bool HasProfile { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoUsed))]
    public partial IReadOnlyList<PromptFactItem> Used { get; private set; } = [];

    public bool HasNoUsed => Used.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRemoved))]
    public partial IReadOnlyList<PromptFactItem> Removed { get; private set; } = [];

    public bool HasRemoved => Removed.Count > 0;

    /// <summary>Mục hợp với bài nhưng không được gửi, kèm lý do.</summary>
    [ObservableProperty]
    public partial string? Skipped { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PromptFactItem> PinOptions { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PinCommand))]
    public partial PromptFactItem? SelectedPin { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PinCommand), nameof(RemoveCommand), nameof(RestoreCommand))]
    public partial bool CanEdit { get; private set; }

    public void Show(ProfileFacts? profile, TopicItemViewModel? article, ArticleFacts? facts)
    {
        _article = article;
        HasProfile = profile is not null && article is not null && facts is not null;
        CanEdit = HasProfile && canEdit();
        SelectedPin = null;
        if (!HasProfile)
        {
            (Used, Removed, PinOptions, Skipped) = ([], [], [], null);
            return;
        }

        Title = $"Thông tin thật dùng cho bài này · {profile!.Name}";
        var pinned = article!.Facts?.Pinned ?? [];
        var excluded = article.Facts?.Excluded ?? [];
        Used = [.. facts!.Used.Select(f => Item(f, pinned.Contains(f.Id) ? "đã ghim" : null))];
        Removed = [.. profile.Facts.Where(f => excluded.Contains(f.Id)).Select(f => Item(f, null))];
        PinOptions = [.. profile.Facts
            .Where(f => f.Data.Active && !f.IsExpired(profile.Today) && !excluded.Contains(f.Id) && !facts.Used.Contains(f))
            .Select(f => Item(f, null))];
        List<string> skipped = [];
        if (facts.TooLong.Count > 0)
        {
            skipped.Add($"Không đủ chỗ cho: {Names(facts.TooLong)}. Ghim mục quan trọng để ưu tiên.");
        }

        if (facts.Expired.Count > 0)
        {
            skipped.Add($"Quá ngày kiểm tra lại nên không gửi: {Names(facts.Expired)}.");
        }

        Skipped = skipped.Count == 0 ? null : string.Join('\n', skipped);
    }

    private static string Names(IEnumerable<FactDto> facts) => string.Join(", ", facts.Select(f => f.Data.Name));

    private static PromptFactItem Item(FactDto fact, string? state) => new(fact.Id, $"{fact.Data.Name} ({FactFormViewModel.NameOf(fact.Data.Kind)})", state);

    private bool CanPin() => CanEdit && SelectedPin is not null;

    [RelayCommand(CanExecute = nameof(CanPin))]
    private Task PinAsync() => ChangeAsync(SelectedPin, (pinned, excluded, id) => pinned.Add(id));

    private bool CanChange(PromptFactItem? item) => CanEdit;

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task RemoveAsync(PromptFactItem? item) => ChangeAsync(item, (pinned, excluded, id) =>
    {
        pinned.Remove(id);
        excluded.Add(id);
    });

    [RelayCommand(CanExecute = nameof(CanChange))]
    private Task RestoreAsync(PromptFactItem? item) => ChangeAsync(item, (pinned, excluded, id) => excluded.Remove(id));

    private async Task ChangeAsync(PromptFactItem? item, Action<List<Guid>, List<Guid>, Guid> change)
    {
        if (item is null || _article is not { } article)
        {
            return;
        }

        List<Guid> pinned = [.. article.Facts?.Pinned ?? []];
        List<Guid> excluded = [.. article.Facts?.Excluded ?? []];
        change(pinned, excluded, item.Id);
        await save(article.Id, new TopicFactsDto(pinned, excluded));
    }
}
