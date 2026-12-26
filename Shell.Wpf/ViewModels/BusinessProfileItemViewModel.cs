using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.BusinessFacts.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một hồ sơ: thông tin chung, các mục và phần lấy từ tài liệu đang làm dở.</summary>
public sealed partial class BusinessProfileItemViewModel : ObservableObject
{
    private readonly IBusinessFactService _service;
    private readonly IWritingStyleService _documents;
    private readonly IDialogService _dialogs;
    private readonly Func<AiModelChoice?> _model;
    private readonly Action _renamed;
    private CancellationTokenSource? _work;
    private Guid? _editingId;
    private string? _documentLink;
    private bool _loaded;
    private bool _applying;

    public BusinessProfileItemViewModel(
        IBusinessFactService service, IWritingStyleService documents, IDialogService dialogs, BusinessProfileDto profile, Func<AiModelChoice?> model, Action renamed)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _service = service;
        _documents = documents;
        _dialogs = dialogs;
        _model = model;
        _renamed = renamed;
        Id = profile.Id;
        Name = profile.Name;
        EditedName = profile.Name;
        FactCount = profile.FactCount;
        var info = profile.Info;
        Fields =
        [
            new("Tên thương hiệu", "Tên dùng trong bài.", info.Brand, OnInfoChanged),
            new("Bán gì, cho ai", "Ví dụ: đèn và đồ trang trí cho nhà phố, căn hộ.", info.Offer, OnInfoChanged),
            new("Khu vực phục vụ", "Ví dụ: showroom ở Hà Nội, giao toàn quốc.", info.Area, OnInfoChanged),
            new("Điểm khác biệt", "Chỉ ghi điều có thật và chứng minh được.", info.Strengths, OnInfoChanged),
            new("Cách liên hệ", "Số điện thoại, website, địa chỉ được phép đăng công khai.", info.Contact, OnInfoChanged),
            new("Điều không được viết", "Ví dụ: không nói \"rẻ nhất\", không nhắc tên đối thủ.", info.Avoid, OnInfoChanged),
        ];
    }

    public Guid Id { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    public partial string Name { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    public partial string EditedName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FactCountText))]
    public partial int FactCount { get; private set; }

    public string FactCountText => $"{FactCount} mục thông tin";

    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    private bool CanRename() => !string.IsNullOrWhiteSpace(EditedName) && EditedName.Trim() != Name;

    [RelayCommand(CanExecute = nameof(CanRename))]
    private Task RenameAsync() => TryAsync(async () =>
    {
        if (Succeeded(await _service.RenameAsync(Id, EditedName, CancellationToken.None)) is { } name)
        {
            Name = name;
            EditedName = name;
            _renamed();
        }
    });

    // ---- Thông tin chung

    public IReadOnlyList<InfoFieldViewModel> Fields { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveInfoCommand))]
    public partial bool IsInfoDirty { get; private set; }

    private void OnInfoChanged()
    {
        if (!_applying)
        {
            IsInfoDirty = true;
        }
    }

    [RelayCommand(CanExecute = nameof(IsInfoDirty))]
    private Task SaveInfoAsync() => TryAsync(async () =>
    {
        var info = new BusinessInfo(Fields[0].Value, Fields[1].Value, Fields[2].Value, Fields[3].Value, Fields[4].Value, Fields[5].Value);
        if (Succeeded(await _service.SaveInfoAsync(Id, info, CancellationToken.None)) is { } saved)
        {
            _applying = true;
            string[] values = [saved.Brand, saved.Offer, saved.Area, saved.Strengths, saved.Contact, saved.Avoid];
            for (var i = 0; i < values.Length; i++)
            {
                Fields[i].Value = values[i];
            }

            _applying = false;
            IsInfoDirty = false;
        }
    });

    // ---- Các mục

    public ObservableCollection<FactItemViewModel> Facts { get; } = [];

    /// <summary>Nhắc khi có mục đang dùng đã quá ngày kiểm tra lại.</summary>
    public string? ExpiredWarning => Facts.Count(f => f.IsExpired && f.IsActive) is > 0 and var count
        ? $"{count} mục đã quá ngày kiểm tra lại nên không được đưa vào bài."
        : null;

    /// <summary>Mục đang mở để thêm hoặc sửa.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(IsNotEditing))]
    [NotifyCanExecuteChangedFor(nameof(NewFactCommand), nameof(EditFactCommand), nameof(DeleteFactCommand))]
    public partial FactFormViewModel? Editor { get; private set; }

    [ObservableProperty]
    public partial string EditorTitle { get; private set; } = string.Empty;

    public bool IsEditing => Editor is not null;

    public bool IsNotEditing => !IsEditing;

    /// <summary>Tải các mục lần đầu mở hồ sơ; lỗi thì lần sau thử lại.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            var facts = await _service.ListFactsAsync(Id, CancellationToken.None);
            Facts.Clear();
            foreach (var fact in facts)
            {
                Facts.Add(Item(fact));
            }

            OnFactsChanged();
        }
        catch (Exception ex)
        {
            _loaded = false;
            _dialogs.ShowError($"Không tải được các mục thông tin: {ex.Message}");
        }
    }

    private FactItemViewModel Item(FactDto fact) => new(fact, _service.Today, SetActiveAsync);

    private void OnFactsChanged()
    {
        FactCount = Facts.Count;
        OnPropertyChanged(nameof(ExpiredWarning));
    }

    private async Task<bool> SetActiveAsync(FactItemViewModel item, bool active)
    {
        try
        {
            if (Succeeded(await _service.UpdateFactAsync(item.Fact.Id, item.Fact.Data with { Active = active }, CancellationToken.None)) is not { } saved)
            {
                return false;
            }

            item.Fact = saved;
            OnPropertyChanged(nameof(ExpiredWarning));
            return true;
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
            return false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private void NewFact() => OpenEditor(null, "Thêm mục thông tin", new FactInput(FactKind.Product, "", "", "", null, null));

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private void EditFact(FactItemViewModel? item)
    {
        if (item is not null)
        {
            OpenEditor(item.Fact.Id, "Sửa mục thông tin", item.Fact.Data);
        }
    }

    private void OpenEditor(Guid? id, string title, FactInput fact)
    {
        _editingId = id;
        EditorTitle = title;
        Editor = new FactFormViewModel(fact);
    }

    [RelayCommand]
    private void CloseEditor() => Editor = null;

    [RelayCommand]
    private Task SaveFactAsync() => TryAsync(async () =>
    {
        if (Editor is { } editor && await StoreAsync(_editingId, editor.ToInput()))
        {
            Editor = null;
        }
    });

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private Task DeleteFactAsync(FactItemViewModel? item) => TryAsync(async () =>
    {
        if (item is not null && _dialogs.Confirm($"Xóa mục \"{item.Name}\"? Muốn tạm ngưng thì chỉ cần bỏ tick."))
        {
            await _service.DeleteFactAsync(item.Fact.Id, CancellationToken.None);
            Facts.Remove(item);
            OnFactsChanged();
        }
    });

    private async Task<bool> StoreAsync(Guid? id, FactInput input)
    {
        var result = id is { } known
            ? await _service.UpdateFactAsync(known, input, CancellationToken.None)
            : await _service.AddFactAsync(Id, input, CancellationToken.None);
        if (Succeeded(result) is not { } saved)
        {
            return false;
        }

        var index = Facts.ToList().FindIndex(f => f.Fact.Id == saved.Id);
        if (index >= 0)
        {
            Facts[index] = Item(saved);
        }
        else
        {
            Facts.Add(Item(saved));
        }

        OnFactsChanged();
        return true;
    }

    // ---- Lấy từ tài liệu

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadUrlCommand))]
    public partial string DocumentUrl { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExtractCommand))]
    public partial string Document { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(ReadUrlCommand), nameof(PickFileCommand), nameof(ExtractCommand), nameof(SaveDraftsCommand), nameof(DiscardDraftsCommand))]
    public partial bool IsWorking { get; private set; }

    public bool IsIdle => !IsWorking;

    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    public ObservableCollection<FactDraftViewModel> Drafts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoDrafts))]
    [NotifyCanExecuteChangedFor(nameof(SaveDraftsCommand), nameof(DiscardDraftsCommand))]
    public partial bool HasDrafts { get; private set; }

    public bool HasNoDrafts => !HasDrafts;

    partial void OnDocumentChanged(string value)
    {
        // Xóa trắng để dán tài liệu khác thì link cũ không còn đúng.
        if (value.Length == 0)
        {
            _documentLink = null;
        }
    }

    private bool CanReadUrl() => IsIdle && !string.IsNullOrWhiteSpace(DocumentUrl);

    [RelayCommand(CanExecute = nameof(CanReadUrl))]
    private Task ReadUrlAsync() => ReadAsync("Đang lấy nội dung từ link…", ct => _documents.ReadUrlAsync(DocumentUrl, ct), isLink: true);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task PickFileAsync()
    {
        if (_dialogs.PickArticleFile() is { } path)
        {
            await ReadAsync("Đang đọc tệp…", ct => _documents.ReadFileAsync(path, ct), isLink: false);
        }
    }

    private Task ReadAsync(string progress, Func<CancellationToken, Task<Result<SampleInput>>> read, bool isLink) => WorkAsync(progress, async ct =>
    {
        if (Succeeded(await read(ct)) is not { } document)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(Document) && !_dialogs.Confirm("Thay nội dung đang có trong ô tài liệu?"))
        {
            return;
        }

        Document = string.IsNullOrWhiteSpace(document.Title) ? document.Content : $"{document.Title}\n{document.Content}";
        _documentLink = isLink ? document.Source : null;
    });

    private bool CanExtract() => IsIdle && _model() is not null && !string.IsNullOrWhiteSpace(Document);

    [RelayCommand(CanExecute = nameof(CanExtract))]
    private async Task ExtractAsync()
    {
        if (_model() is not { } model)
        {
            return;
        }

        if (_service.CheckDocument(Document) is { IsFailure: true } invalid)
        {
            _dialogs.ShowError(invalid.Error.Message);
            return;
        }

        if (HasDrafts && !_dialogs.Confirm("Bỏ các mục vừa tách mà chưa lưu?"))
        {
            return;
        }

        SetDrafts([]);
        var (facts, dropped, errors, link) = (new List<ExtractedFact>(), 0, new List<string>(), _documentLink);
        await WorkAsync("AI đang tách tài liệu…", async ct =>
        {
            await foreach (var lot in _service.ExtractAsync(Document, model, ct))
            {
                facts.AddRange(lot.Facts);
                dropped += lot.Dropped;
                if (lot.Error is not null)
                {
                    errors.Add(lot.Total > 1 ? $"Phần {lot.Number}/{lot.Total} bị lỗi: {lot.Error}" : lot.Error);
                    Notice = errors[0];
                    if (errors.Count == 1)
                    {
                        _dialogs.ShowError(errors[0]);
                    }
                }

                if (lot.Number < lot.Total)
                {
                    ProgressText = $"AI đang tách tài liệu… phần {lot.Number + 1}/{lot.Total}";
                }
            }
        });

        // Hủy giữa chừng thì vẫn giữ các phần đã xong.
        await EnsureLoadedAsync();
        var names = facts.CountBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        SetDrafts([.. facts.Select(f => new FactDraftViewModel(
            f, link, Facts.FirstOrDefault(e => string.Equals(e.Name, f.Name, StringComparison.OrdinalIgnoreCase))?.Fact, names[f.Name] > 1, _service.Today))]);
        List<string> notes = [.. errors.Take(1)];
        if (facts.Count > 0)
        {
            notes.Add($"Tách được {facts.Count} mục. Hãy xem lại rồi lưu.");
        }
        else if (errors.Count == 0 && Notice is null)
        {
            notes.Add("AI không tìm thấy mục nào dùng được trong tài liệu.");
        }

        if (dropped > 0)
        {
            notes.Add($"Đã bỏ {dropped} mục AI đưa ra mà không có căn cứ trong tài liệu.");
        }

        Notice = notes.Count > 0 ? string.Join(' ', notes) : Notice;
    }

    [RelayCommand]
    private void CancelWork() => _work?.Cancel();

    private bool CanUseDrafts() => IsIdle && HasDrafts;

    [RelayCommand(CanExecute = nameof(CanUseDrafts))]
    private Task SaveDraftsAsync() => TryAsync(async () =>
    {
        var saved = 0;
        foreach (var draft in Drafts.Where(d => d.IsChecked).ToList())
        {
            if (!await StoreAsync(draft.Existing is { } old && draft.ReplaceExisting ? old.Id : null, draft.ToInput()))
            {
                break;
            }

            Drafts.Remove(draft);
            saved++;
        }

        SetDrafts([.. Drafts]);
        Notice = saved == 0 ? "Chưa lưu mục nào. Hãy tick mục cần lưu."
            : HasDrafts ? $"Đã lưu {saved} mục, còn {Drafts.Count} mục chưa lưu."
            : $"Đã lưu {saved} mục.";
    });

    [RelayCommand(CanExecute = nameof(CanUseDrafts))]
    private void DiscardDrafts()
    {
        if (_dialogs.Confirm($"Bỏ {Drafts.Count} mục chưa lưu?"))
        {
            SetDrafts([]);
            Notice = null;
        }
    }

    public void NotifyModelChanged() => ExtractCommand.NotifyCanExecuteChanged();

    private void SetDrafts(IReadOnlyList<FactDraftViewModel> drafts)
    {
        Drafts.Clear();
        foreach (var draft in drafts)
        {
            Drafts.Add(draft);
        }

        HasDrafts = Drafts.Count > 0;
    }

    private async Task WorkAsync(string progress, Func<CancellationToken, Task> work)
    {
        using var cancel = new CancellationTokenSource();
        _work = cancel;
        Notice = null;
        ProgressText = progress;
        IsWorking = true;
        try
        {
            await work(cancel.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Notice = "Đã hủy.";
        }
        catch (Exception ex)
        {
            Notice = $"Không thực hiện được: {ex.Message}";
            _dialogs.ShowError(Notice);
        }
        finally
        {
            _work = null;
            IsWorking = false;
            ProgressText = string.Empty;
        }
    }

    private async Task TryAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
    }

    /// <summary>Giá trị khi thành công; báo lỗi và trả về null khi thất bại.</summary>
    private T? Succeeded<T>(Result<T> result)
        where T : class
    {
        if (result.IsSuccess)
        {
            return result.Value;
        }

        _dialogs.ShowError(result.Error.Message);
        return null;
    }
}
