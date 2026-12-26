using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một văn phong: bài mẫu, bộ quy tắc và phần đang soạn dở.</summary>
public sealed partial class WritingStyleItemViewModel : ObservableObject
{
    private const int RecommendedSamples = 3;

    private readonly IWritingStyleService _service;
    private readonly IDialogService _dialogs;
    private readonly IArticleReviewService _reviews;
    private readonly Func<AiModelChoice?> _model;
    private readonly Action _renamed;
    private CancellationTokenSource? _reading;
    private CancellationTokenSource? _analyzing;
    private Guid? _editingId;
    private string? _source;
    private bool _loaded;

    public WritingStyleItemViewModel(IWritingStyleService service, IDialogService dialogs, IArticleReviewService reviews, WritingStyleDto style, Func<AiModelChoice?> model, Action renamed)
    {
        _service = service;
        _dialogs = dialogs;
        _reviews = reviews;
        _model = model;
        _renamed = renamed;
        Id = style.Id;
        Name = style.Name;
        EditedName = style.Name;
        SampleCount = style.SampleCount;
        var guide = style.Guide;
        Fields =
        [
            new("Xưng hô", "Ví dụ: xưng \"mình\", gọi người đọc là \"bạn\".", guide.Address, OnFieldChanged),
            new("Giọng điệu", "Ví dụ: thân thiện, ít thuật ngữ.", guide.Tone, OnFieldChanged),
            new("Câu và đoạn", "Độ dài câu, độ dài đoạn, cách dùng danh sách.", guide.Sentences, OnFieldChanged),
            new("Mở bài", "Cách vào bài.", guide.Opening, OnFieldChanged),
            new("Kết bài", "Cách kết và kêu gọi hành động.", guide.Closing, OnFieldChanged),
            new("Tiêu đề", "Cách đặt tiêu đề và chia mục.", guide.Headings, OnFieldChanged),
            new("Từ hay dùng", "Mỗi dòng một từ hoặc cụm từ.", guide.PreferredWords, OnFieldChanged),
            new("Từ nên tránh", "Mỗi dòng một từ hoặc cụm từ.", guide.AvoidWords, OnFieldChanged),
            new("Câu ví dụ", "Mỗi dòng một câu lấy nguyên văn từ bài mẫu.", guide.Examples, OnFieldChanged),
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
    [NotifyPropertyChangedFor(nameof(SampleCountText))]
    public partial int SampleCount { get; private set; }

    public string SampleCountText => $"{SampleCount} bài mẫu";

    // ---- Bài mẫu

    public ObservableCollection<SampleItemViewModel> Samples { get; } = [];

    /// <summary>Nhắc khi số bài đang tick quá ít; null khi đủ.</summary>
    public string? SampleWarning => Included switch
    {
        0 => "Chưa có bài nào được tick. Hãy thêm 3–5 bài anh ưng ý.",
        < RecommendedSamples => $"Mới có {Included} bài được tick. Nên có 3–5 bài, ít hơn thì kết quả dễ lệch.",
        _ => null,
    };

    private int Included => Samples.Count(s => s.Included);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotEditing))]
    [NotifyCanExecuteChangedFor(nameof(NewSampleCommand), nameof(EditSampleCommand), nameof(DeleteSampleCommand))]
    public partial bool IsEditing { get; private set; }

    public bool IsNotEditing => !IsEditing;

    [ObservableProperty]
    public partial string EditorTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SampleTitle { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveSampleCommand))]
    public partial string SampleContent { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadUrlCommand))]
    public partial string SampleUrl { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadUrlCommand), nameof(PickFileCommand), nameof(SaveSampleCommand))]
    public partial bool IsReading { get; private set; }

    /// <summary>Tải bài mẫu lần đầu mở văn phong; lỗi thì lần sau thử lại.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            var samples = await _service.ListSamplesAsync(Id, CancellationToken.None);
            Samples.Clear();
            foreach (var sample in samples)
            {
                Samples.Add(new SampleItemViewModel(sample, SetIncludedAsync));
            }

            OnSamplesChanged();
        }
        catch (Exception ex)
        {
            _loaded = false;
            _dialogs.ShowError($"Không tải được bài mẫu: {ex.Message}");
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private void NewSample() => OpenEditor(null, "Thêm bài mẫu", "", "", null);

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private void EditSample(SampleItemViewModel? sample)
    {
        if (sample is not null)
        {
            OpenEditor(sample.Id, "Sửa bài mẫu", sample.Title, sample.Content, sample.Source);
        }
    }

    private void OpenEditor(Guid? id, string heading, string title, string content, string? source)
    {
        _editingId = id;
        _source = source;
        EditorTitle = heading;
        SampleTitle = title;
        SampleContent = content;
        SampleUrl = string.Empty;
        IsEditing = true;
    }

    [RelayCommand]
    private void CancelSample()
    {
        _reading?.Cancel();
        IsEditing = false;
    }

    private bool CanRead() => !IsReading;

    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task PickFileAsync()
    {
        if (_dialogs.PickArticleFile() is { } path)
        {
            await ReadAsync(ct => _service.ReadFileAsync(path, ct));
        }
    }

    private bool CanReadUrl() => !IsReading && !string.IsNullOrWhiteSpace(SampleUrl);

    [RelayCommand(CanExecute = nameof(CanReadUrl))]
    private Task ReadUrlAsync() => ReadAsync(ct => _service.ReadUrlAsync(SampleUrl, ct));

    private async Task ReadAsync(Func<CancellationToken, Task<Result<SampleInput>>> read)
    {
        using var cancel = new CancellationTokenSource();
        _reading = cancel;
        IsReading = true;
        try
        {
            var result = await read(cancel.Token);
            if (cancel.IsCancellationRequested)
            {
                return;
            }

            if (result.IsFailure)
            {
                _dialogs.ShowError(result.Error.Message);
                return;
            }

            if (!string.IsNullOrWhiteSpace(SampleContent) && !_dialogs.Confirm("Thay nội dung đang có trong ô soạn bằng bài vừa lấy?"))
            {
                return;
            }

            SampleTitle = result.Value.Title;
            SampleContent = result.Value.Content;
            _source = result.Value.Source;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Người dùng đã đóng ô soạn.
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
        finally
        {
            _reading = null;
            IsReading = false;
        }
    }

    private bool CanSaveSample() => !IsReading && !string.IsNullOrWhiteSpace(SampleContent);

    [RelayCommand(CanExecute = nameof(CanSaveSample))]
    private async Task SaveSampleAsync()
    {
        var input = new SampleInput(SampleTitle, SampleContent, _source);
        try
        {
            Result result = _editingId is { } id
                ? await _service.UpdateSampleAsync(id, input, CancellationToken.None)
                : await _service.AddSampleAsync(Id, input, CancellationToken.None);
            if (result.IsFailure)
            {
                _dialogs.ShowError(result.Error.Message);
                return;
            }

            IsEditing = false;
            _loaded = false;
            await EnsureLoadedAsync();
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotEditing))]
    private async Task DeleteSampleAsync(SampleItemViewModel? sample)
    {
        if (sample is null || !_dialogs.Confirm($"Xóa bài mẫu \"{sample.Title}\"?"))
        {
            return;
        }

        try
        {
            await _service.DeleteSampleAsync(sample.Id, CancellationToken.None);
            Samples.Remove(sample);
            OnSamplesChanged();
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
    }

    /// <summary>Trả về false khi chưa lưu được, để dòng trả lại dấu tick cũ.</summary>
    private async Task<bool> SetIncludedAsync(Guid id, bool included)
    {
        OnSamplesChanged();
        try
        {
            var result = await _service.SetIncludedAsync(id, included, CancellationToken.None);
            if (result.IsSuccess)
            {
                return true;
            }

            _dialogs.ShowError(result.Error.Message);
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }

        return false;
    }

    private void OnSamplesChanged()
    {
        SampleCount = Samples.Count;
        OnPropertyChanged(nameof(SampleWarning));
        AnalyzeCommand.NotifyCanExecuteChanged();
        ScoreSamplesCommand.NotifyCanExecuteChanged();
    }

    // ---- Quy tắc văn phong

    public IReadOnlyList<GuideFieldViewModel> Fields { get; }

    public bool HasProposals => Fields.Any(f => f.Proposed is not null);

    public bool IsGuideDirty => Fields.Any(f => f.IsDirty);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(SuggestCommand), nameof(ScoreSamplesCommand))]
    public partial bool IsAnalyzing { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    /// <summary>0 = Bài mẫu, 1 = Quy tắc văn phong.</summary>
    [ObservableProperty]
    public partial int SelectedTab { get; set; }

    private bool CanAnalyze() => !IsAnalyzing && Included > 0 && _model() is not null;

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private Task AnalyzeAsync() => AskAiAsync("Đã hủy phân tích.", async (model, ct) =>
    {
        var result = await _service.AnalyzeAsync(Id, model, ct);
        if (result.IsFailure)
        {
            return result;
        }

        var analysis = result.Value;
        Apply(analysis.Guide, $"Đã phân tích {analysis.SampleCount} bài."
            + (analysis.ShortenedCount > 0 ? $" {analysis.ShortenedCount} bài quá dài nên chỉ gửi phần đầu và phần cuối." : ""));
        return result;
    });

    /// <summary>Mô tả giọng văn mong muốn; để trống thì AI dựa vào tên văn phong và các mục đã điền.</summary>
    [ObservableProperty]
    public partial string Brief { get; set; } = string.Empty;

    private bool CanSuggest() => !IsAnalyzing && _model() is not null;

    [RelayCommand(CanExecute = nameof(CanSuggest))]
    private Task SuggestAsync() => AskAiAsync("Đã hủy gợi ý.", async (model, ct) =>
    {
        var result = await _service.SuggestAsync(new StyleBrief(Name, Brief, Guide()), model, ct);
        if (result.IsSuccess)
        {
            Apply(result.Value, "AI đã gợi ý quy tắc.");
        }

        return result;
    });

    private async Task AskAiAsync(string cancelled, Func<AiModelChoice, CancellationToken, Task<Result>> ask)
    {
        if (_model() is not { } model)
        {
            return;
        }

        using var cancel = new CancellationTokenSource();
        _analyzing = cancel;
        IsAnalyzing = true;
        Notice = null;
        try
        {
            var result = await ask(model, cancel.Token);
            if (result.IsFailure)
            {
                _dialogs.ShowError(result.Error.Message);
                return;
            }

            SelectedTab = 1;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Notice = cancelled;
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
        finally
        {
            _analyzing = null;
            IsAnalyzing = false;
        }
    }

    private void Apply(StyleGuide guide, string done)
    {
        string[] values = [guide.Address, guide.Tone, guide.Sentences, guide.Opening, guide.Closing, guide.Headings, guide.PreferredWords, guide.AvoidWords, guide.Examples];
        for (var i = 0; i < values.Length; i++)
        {
            // Mục đang trống thì điền luôn; mục đã có chữ thì để người dùng so và chọn.
            var field = Fields[i];
            field.Proposed = null;
            if (string.IsNullOrWhiteSpace(field.Value))
            {
                field.Value = values[i];
            }
            else if (values[i].Length > 0 && values[i] != field.Value.Trim())
            {
                field.Proposed = values[i];
            }
        }

        Notice = done
            + (HasProposals ? " Mục đã có chữ thì bản mới hiện bên dưới để chọn." : "")
            + " Xem lại rồi bấm Lưu quy tắc.";
    }

    private StyleGuide Guide()
    {
        var v = Fields.Select(f => f.Value).ToArray();
        return new StyleGuide(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8]);
    }

    private bool CanScoreSamples() => CanAnalyze() && StyleReviewText.ToGuide(Guide()) is not null;

    /// <summary>Chấm chính các bài mẫu: điểm thấp nghĩa là quy tắc chưa tả đúng giọng của chúng.</summary>
    [RelayCommand(CanExecute = nameof(CanScoreSamples))]
    private async Task ScoreSamplesAsync()
    {
        if (_model() is not { } model || StyleReviewText.ToGuide(Guide()) is not { } guide)
        {
            return;
        }

        using var cancel = new CancellationTokenSource();
        _analyzing = cancel;
        IsAnalyzing = true;
        Notice = null;
        SelectedTab = 0;
        var points = new List<int>();
        var failed = false;
        try
        {
            foreach (var sample in Samples.Where(s => s.Included).ToList())
            {
                sample.ScoreText = "Đang chấm…";
                try
                {
                    var score = await _reviews.JudgeSampleAsync(sample.Content, guide, model, cancel.Token);
                    sample.ScoreText = StyleReviewText.Short(score);
                    points.Add(score.Points);
                }
                catch (AiException ex)
                {
                    sample.ScoreText = $"Chưa chấm được: {ex.Message}";
                    if (!failed)
                    {
                        failed = true;
                        _dialogs.ShowError(sample.ScoreText);
                    }
                }
            }

            if (points.Count > 0)
            {
                var lowest = points.Min();
                Notice = $"Đã chấm {points.Count} bài mẫu, thấp nhất {lowest} điểm. "
                    + (lowest < ReviewSettings.DefaultThreshold ? "Bài mẫu mà điểm thấp thì nên sửa quy tắc, hoặc hạ ngưỡng khi chấm bài." : "Quy tắc tả đúng các bài này.");
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            foreach (var sample in Samples.Where(s => s.ScoreText == "Đang chấm…"))
            {
                sample.ScoreText = null;
            }

            Notice = "Đã hủy chấm.";
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
        finally
        {
            _analyzing = null;
            IsAnalyzing = false;
        }
    }

    [RelayCommand]
    private void CancelAnalyze() => _analyzing?.Cancel();

    [RelayCommand]
    private void UseAllProposals()
    {
        foreach (var field in Fields)
        {
            field.UseProposalCommand.Execute(null);
        }
    }

    [RelayCommand]
    private void DiscardProposals()
    {
        foreach (var field in Fields)
        {
            field.Proposed = null;
        }
    }

    [RelayCommand(CanExecute = nameof(IsGuideDirty))]
    private async Task SaveGuideAsync()
    {
        var v = Fields.Select(f => f.Value).ToArray();
        try
        {
            var saved = await _service.SaveGuideAsync(Id, Guide(), CancellationToken.None);
            if (saved.IsFailure)
            {
                _dialogs.ShowError(saved.Error.Message);
                return;
            }

            // Chữ gõ thêm trong lúc đang lưu vẫn là phần chưa lưu.
            for (var i = 0; i < v.Length; i++)
            {
                Fields[i].Saved = v[i];
            }

            OnFieldChanged();
            Notice = "Đã lưu quy tắc văn phong.";
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
    }

    private bool CanRename() => !string.IsNullOrWhiteSpace(EditedName) && EditedName.Trim() != Name;

    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        try
        {
            var renamed = await _service.RenameAsync(Id, EditedName, CancellationToken.None);
            if (renamed.IsFailure)
            {
                _dialogs.ShowError(renamed.Error.Message);
                return;
            }

            Name = renamed.Value;
            EditedName = renamed.Value;
            _renamed();
        }
        catch (Exception ex)
        {
            _dialogs.ShowError(ex.Message);
        }
    }

    private void OnFieldChanged()
    {
        OnPropertyChanged(nameof(HasProposals));
        OnPropertyChanged(nameof(IsGuideDirty));
        SaveGuideCommand.NotifyCanExecuteChanged();
        ScoreSamplesCommand.NotifyCanExecuteChanged();
    }
}

public sealed partial class SampleItemViewModel(SampleDto sample, Func<Guid, bool, Task<bool>> save) : ObservableObject
{
    private bool _reverting;

    public Guid Id { get; } = sample.Id;

    public string Title { get; } = sample.Title;

    public string Content { get; } = sample.Content;

    public string? Source { get; } = sample.Source;

    public string WordsText { get; } = string.Create(KeywordRowViewModel.Vietnamese, $"{sample.WordCount:N0} từ");

    /// <summary>Kết quả chấm thử, không lưu lại.</summary>
    [ObservableProperty]
    public partial string? ScoreText { get; set; }

    [ObservableProperty]
    public partial bool Included { get; set; } = sample.Included;

    /// <summary>Xong khi dấu tick vừa đổi đã được lưu.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    partial void OnIncludedChanged(bool value)
    {
        if (!_reverting)
        {
            Saving = SaveAsync(value);
        }
    }

    private async Task SaveAsync(bool value)
    {
        if (!await save(Id, value) && Included == value)
        {
            _reverting = true;
            Included = !value;
            _reverting = false;
        }
    }
}

/// <summary>Một mục quy tắc; <see cref="Proposed"/> là bản AI vừa đề xuất, null khi không có gì để chọn.</summary>
public sealed partial class GuideFieldViewModel(string label, string hint, string value, Action changed) : ObservableObject
{
    public string Label { get; } = label;

    public string Hint { get; } = hint;

    public string Saved { get; set; } = value;

    public bool IsDirty => Value != Saved;

    [ObservableProperty]
    public partial string Value { get; set; } = value;

    [ObservableProperty]
    public partial string? Proposed { get; set; }

    partial void OnValueChanged(string value) => changed();

    partial void OnProposedChanged(string? value) => changed();

    [RelayCommand]
    private void UseProposal()
    {
        if (Proposed is { } proposed)
        {
            Value = proposed;
            Proposed = null;
        }
    }
}
