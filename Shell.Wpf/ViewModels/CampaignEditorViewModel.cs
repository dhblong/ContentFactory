using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Shell.Wpf.Services;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class CampaignEditorViewModel(ICampaignService service, IDialogService dialogs) : ObservableObject
{
    private const string OnlyTextFilesMessage = "Chỉ nhận tệp .txt (UTF-8), mỗi dòng một chủ đề.";

    private const string ConflictMessage =
        "Chiến dịch đã được thay đổi ở nơi khác. Đã tải lại dữ liệu mới nhất — hãy kiểm tra rồi thử lại.";

    // Throws on invalid bytes instead of silently storing U+FFFD; a UTF-8 BOM is still detected and skipped.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private bool _applying;

    public event EventHandler<Guid>? Saved;

    public ObservableCollection<TopicItemViewModel> Topics { get; } = [];

    public IReadOnlyList<KeyValuePair<CampaignContentType, string>> ContentTypeOptions => DisplayNames.ContentTypeOptions;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew), nameof(IsEditable), nameof(HasCampaign), nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(AddTopicsCommand), nameof(ImportFileCommand), nameof(ImportFilesCommand), nameof(RemoveTopicCommand), nameof(ClearTopicsCommand), nameof(MarkReadyCommand), nameof(BackToDraftCommand), nameof(CancelCampaignCommand))]
    public partial Guid? CampaignId { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditable))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(AddTopicsCommand), nameof(ImportFileCommand), nameof(ImportFilesCommand), nameof(RemoveTopicCommand), nameof(ClearTopicsCommand), nameof(MarkReadyCommand), nameof(BackToDraftCommand), nameof(CancelCampaignCommand))]
    public partial CampaignState? State { get; private set; }

    [ObservableProperty]
    public partial int Version { get; private set; }

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    /// <summary>True when form fields differ from what was last loaded or saved.</summary>
    [ObservableProperty]
    public partial bool IsDirty { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Goal { get; set; }

    [ObservableProperty]
    public partial CampaignContentType ContentType { get; set; }

    [ObservableProperty]
    public partial string Language { get; set; } = "vi";

    [ObservableProperty]
    public partial string? Tone { get; set; }

    [ObservableProperty]
    public partial int VariantsPerTopic { get; set; } = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddTopicsCommand))]
    [NotifyPropertyChangedFor(nameof(PendingTopicLines))]
    public partial string TopicsInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? StatusMessage { get; private set; }

    public bool IsNew => CampaignId is null;

    public bool HasCampaign => CampaignId is not null;

    public bool IsEditable => IsNew || State == CampaignState.Draft;

    /// <summary>Heading of the form: the stored campaign's name, or a placeholder before the first save.</summary>
    public string Title => IsNew ? "Chiến dịch mới" : string.IsNullOrWhiteSpace(Name) ? "(Chưa đặt tên)" : Name;

    /// <summary>Non-blank lines in the paste box: what "Thêm chủ đề" would send (duplicates are dropped by the service).</summary>
    public int PendingTopicLines => TopicsInput.Split('\n').Count(line => !string.IsNullOrWhiteSpace(line));

    partial void OnNameChanged(string value) => MarkDirty();

    partial void OnGoalChanged(string? value) => MarkDirty();

    partial void OnContentTypeChanged(CampaignContentType value) => MarkDirty();

    partial void OnLanguageChanged(string value) => MarkDirty();

    partial void OnToneChanged(string? value) => MarkDirty();

    partial void OnVariantsPerTopicChanged(int value) => MarkDirty();

    public void StartNew()
    {
        Reset();
        IsOpen = true;
    }

    public void Close()
    {
        Reset();
        IsOpen = false;
    }

    public async Task LoadAsync(Guid id)
    {
        var result = await service.GetAsync(id, CancellationToken.None);
        if (result.IsFailure)
        {
            dialogs.ShowError(result.Error.Message);
            return;
        }

        Apply(result.Value);
        StatusMessage = null;
        IsOpen = true;
    }

    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task SaveAsync()
    {
        var result = CampaignId is { } id
            ? await service.UpdateDetailsAsync(id, Version, CurrentInput(), CancellationToken.None)
            : await service.CreateAsync(CurrentInput(), CancellationToken.None);
        if (await ApplyAndNotifyAsync(result))
        {
            StatusMessage = "Đã lưu.";
        }
    }

    private bool CanAddTopics() => HasCampaign && IsEditable && !string.IsNullOrWhiteSpace(TopicsInput);

    [RelayCommand(CanExecute = nameof(CanAddTopics))]
    private async Task AddTopicsAsync()
    {
        if (await ImportAsync(TopicsInput))
        {
            TopicsInput = string.Empty;
        }
    }

    private bool CanEditTopics() => HasCampaign && IsEditable;

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ImportFileAsync()
    {
        if (dialogs.PickTextFile() is { } path)
        {
            await ImportFilesAsync([path]);
        }
    }

    /// <summary>Imports files dropped onto the topics area: every .txt in one batch, other files skipped and reported.</summary>
    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ImportFilesAsync(IReadOnlyList<string>? paths)
    {
        if (paths is not { Count: > 0 })
        {
            return;
        }

        var textFiles = paths.Where(p => string.Equals(Path.GetExtension(p), ".txt", StringComparison.OrdinalIgnoreCase)).ToList();
        if (textFiles.Count == 0)
        {
            dialogs.ShowError(OnlyTextFilesMessage);
            return;
        }

        var texts = new List<string>(textFiles.Count);
        foreach (var path in textFiles)
        {
            if (await ReadUtf8Async(path) is not { } text)
            {
                return;
            }

            texts.Add(text);
        }

        var skipped = paths.Count - textFiles.Count;
        if (await ImportAsync(string.Join('\n', texts)) && skipped > 0)
        {
            StatusMessage += $" Đã bỏ qua {skipped} tệp không phải .txt.";
        }
    }

    /// <summary>The file's text, or null after telling the user why it could not be read.</summary>
    private async Task<string?> ReadUtf8Async(string path)
    {
        try
        {
            return await File.ReadAllTextAsync(path, StrictUtf8);
        }
        catch (DecoderFallbackException)
        {
            dialogs.ShowError("Tệp không phải UTF-8. Hãy lưu lại tệp với mã hóa UTF-8 (ví dụ trong Notepad: Lưu thành → Mã hóa UTF-8) rồi thử lại.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            dialogs.ShowError($"Không đọc được tệp \"{Path.GetFileName(path)}\": {ex.Message}");
        }

        return null;
    }

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task RemoveTopicAsync(TopicItemViewModel? topic)
    {
        if (topic is not null && await SaveUnsavedDetailsAsync())
        {
            await ApplyAndNotifyAsync(await service.RemoveTopicAsync(CampaignId!.Value, Version, topic.Id, CancellationToken.None));
        }
    }

    [RelayCommand(CanExecute = nameof(CanEditTopics))]
    private async Task ClearTopicsAsync()
    {
        if (dialogs.Confirm("Xóa tất cả chủ đề của chiến dịch này?") && await SaveUnsavedDetailsAsync())
        {
            await ApplyAndNotifyAsync(await service.ClearTopicsAsync(CampaignId!.Value, Version, CancellationToken.None));
        }
    }

    private bool CanMarkReady() => State == CampaignState.Draft;

    [RelayCommand(CanExecute = nameof(CanMarkReady))]
    private Task MarkReadyAsync() => ChangeStateAsync(CampaignAction.MarkReady);

    private bool CanBackToDraft() => State == CampaignState.Ready;

    [RelayCommand(CanExecute = nameof(CanBackToDraft))]
    private Task BackToDraftAsync() => ChangeStateAsync(CampaignAction.BackToDraft);

    private bool CanCancelCampaign() => State is CampaignState.Draft or CampaignState.Ready or CampaignState.Running or CampaignState.Paused;

    [RelayCommand(CanExecute = nameof(CanCancelCampaign))]
    private async Task CancelCampaignAsync()
    {
        if (dialogs.Confirm("Hủy chiến dịch này? Không thể hoàn tác."))
        {
            await ChangeStateAsync(CampaignAction.Cancel);
        }
    }

    private async Task ChangeStateAsync(CampaignAction action)
    {
        if (await SaveUnsavedDetailsAsync())
        {
            await ApplyAndNotifyAsync(await service.ChangeStateAsync(CampaignId!.Value, Version, action, CancellationToken.None));
        }
    }

    private async Task<bool> ImportAsync(string text)
    {
        if (!await SaveUnsavedDetailsAsync())
        {
            return false;
        }

        var result = await service.AddTopicsAsync(CampaignId!.Value, Version, text, CancellationToken.None);
        if (!await SucceededAsync(result))
        {
            return false;
        }

        var import = result.Value;
        Apply(import.Campaign);
        // Cleared first so an identical message still counts as new and the toast shows again.
        StatusMessage = null;
        StatusMessage = $"Đã thêm {import.Added}, bỏ {import.SkippedDuplicates} trùng, {import.SkippedBlank} dòng trống.";
        Saved?.Invoke(this, import.Campaign.Id);
        return true;
    }

    // Topic and state actions act on the stored campaign; save pending form edits first so they are not lost.
    private async Task<bool> SaveUnsavedDetailsAsync()
    {
        if (!IsDirty || CampaignId is not { } id)
        {
            return true;
        }

        var result = await service.UpdateDetailsAsync(id, Version, CurrentInput(), CancellationToken.None);
        if (!await SucceededAsync(result))
        {
            return false;
        }

        Apply(result.Value);
        return true;
    }

    private async Task<bool> ApplyAndNotifyAsync(Result<CampaignDto> result)
    {
        if (!await SucceededAsync(result))
        {
            return false;
        }

        Apply(result.Value);
        StatusMessage = null;
        Saved?.Invoke(this, result.Value.Id);
        return true;
    }

    private async Task<bool> SucceededAsync(Result result)
    {
        if (result.IsSuccess)
        {
            return true;
        }

        if (result.Error.Code == CampaignErrorCodes.ConcurrencyConflict && CampaignId is { } id)
        {
            dialogs.ShowError(ConflictMessage);
            await LoadAsync(id);
            Saved?.Invoke(this, id);
            return false;
        }

        dialogs.ShowError(result.Error.Message);
        return false;
    }

    private CampaignDetailsInput CurrentInput() => new(Name, Goal, ContentType, Language, Tone, VariantsPerTopic);

    private void MarkDirty()
    {
        if (!_applying)
        {
            IsDirty = true;
        }
    }

    private void Apply(CampaignDto dto)
    {
        _applying = true;
        try
        {
            Name = dto.Name;
            Goal = dto.Goal;
            ContentType = dto.ContentType;
            Language = dto.Language;
            Tone = dto.Tone;
            VariantsPerTopic = dto.VariantsPerTopic;
        }
        finally
        {
            _applying = false;
        }

        IsDirty = false;
        Version = dto.Version;
        CampaignId = dto.Id;
        State = dto.State;
        Topics.Clear();
        foreach (var topic in dto.Topics)
        {
            Topics.Add(new TopicItemViewModel(topic.Id, topic.Text, topic.Position + 1));
        }
    }

    private void Reset()
    {
        _applying = true;
        try
        {
            Name = string.Empty;
            Goal = null;
            ContentType = CampaignContentType.Social;
            Language = "vi";
            Tone = null;
            VariantsPerTopic = 1;
        }
        finally
        {
            _applying = false;
        }

        IsDirty = false;
        CampaignId = null;
        State = null;
        Version = 0;
        TopicsInput = string.Empty;
        StatusMessage = null;
        Topics.Clear();
    }
}
