using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.BusinessFacts.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Các ô của một mục thông tin, dùng cho cả form sửa và mục AI vừa tách.</summary>
public partial class FactFormViewModel : ObservableObject
{
    private static readonly KeyValuePair<FactKind, string>[] Kinds =
    [
        new(FactKind.Product, "Sản phẩm"),
        new(FactKind.Policy, "Chính sách"),
        new(FactKind.Experience, "Kinh nghiệm thực tế"),
        new(FactKind.Question, "Câu khách hay hỏi"),
    ];

    public FactFormViewModel(FactInput fact)
    {
        ArgumentNullException.ThrowIfNull(fact);
        Kind = fact.Kind;
        Name = fact.Name;
        Content = fact.Content;
        UsedFor = fact.UsedFor;
        Link = fact.Link;
        ReviewBefore = fact.ReviewBefore?.ToDateTime(TimeOnly.MinValue);
        Active = fact.Active;
    }

    public static string NameOf(FactKind kind) => Kinds.First(k => k.Key == kind).Value;

    public IReadOnlyList<KeyValuePair<FactKind, string>> KindOptions => Kinds;

    [ObservableProperty]
    public partial FactKind Kind { get; set; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Content { get; set; }

    [ObservableProperty]
    public partial string UsedFor { get; set; }

    [ObservableProperty]
    public partial string? Link { get; set; }

    [ObservableProperty]
    public partial DateTime? ReviewBefore { get; set; }

    [ObservableProperty]
    public partial bool Active { get; set; }

    public FactInput ToInput() => new(Kind, Name, Content, UsedFor, Link, ReviewBefore is { } date ? DateOnly.FromDateTime(date) : null, Active);
}

/// <summary>Mục AI tách từ tài liệu, chờ người dùng sửa và tick.</summary>
public sealed partial class FactDraftViewModel : FactFormViewModel
{
    public FactDraftViewModel(ExtractedFact fact, string? link, FactDto? existing, bool repeated, DateOnly today)
        : base(new FactInput(
            fact.Kind, fact.Name, fact.Content, fact.UsedFor, link ?? existing?.Data.Link,
            existing is null || existing.IsExpired(today) ? null : existing.Data.ReviewBefore, existing?.Data.Active ?? true))
    {
        Quote = fact.Quote;
        Existing = existing;
        List<string> warnings = [];
        if (fact.UnknownNumbers.Count > 0)
        {
            warnings.Add($"Tài liệu không có số {string.Join(", ", fact.UnknownNumbers)}. Hãy kiểm tra lại.");
        }

        if (existing is not null)
        {
            warnings.Add("Hồ sơ đã có mục cùng tên. Hãy so hai bản rồi tick nếu muốn dùng bản mới.");
        }

        if (repeated)
        {
            warnings.Add("AI tách ra nhiều mục cùng tên này.");
        }

        Warning = warnings.Count == 0 ? null : string.Join(' ', warnings);
        IsChecked = Warning is null;
    }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public string Quote { get; }

    public string? Warning { get; }

    /// <summary>Mục cùng tên đang có trong hồ sơ.</summary>
    public FactDto? Existing { get; }

    /// <summary>Thay mục đang có; bỏ tick thì lưu thành mục mới.</summary>
    [ObservableProperty]
    public partial bool ReplaceExisting { get; set; } = true;
}

public sealed partial class FactItemViewModel : ObservableObject
{
    private readonly Func<FactItemViewModel, bool, Task<bool>> _setActive;
    private bool _reverting;

    public FactItemViewModel(FactDto fact, DateOnly today, Func<FactItemViewModel, bool, Task<bool>> setActive)
    {
        ArgumentNullException.ThrowIfNull(fact);
        _setActive = setActive;
        Fact = fact;
        IsExpired = fact.IsExpired(today);
        _reverting = true;
        IsActive = fact.Data.Active;
        _reverting = false;
    }

    public FactDto Fact { get; set; }

    public string Name => Fact.Data.Name;

    public string KindText => FactFormViewModel.NameOf(Fact.Data.Kind);

    public string Preview => Fact.Data.Content.ReplaceLineEndings(" ");

    public string UsedForText => Fact.Data.UsedFor.Length == 0 ? "Dùng cho mọi bài" : $"Dùng cho: {Fact.Data.UsedFor}";

    public bool IsExpired { get; }

    public string? ReviewText => Fact.Data.ReviewBefore is not { } date ? null
        : IsExpired ? $"Quá ngày kiểm tra lại ({date:dd/MM/yyyy}) nên không được đưa vào bài. Sửa ngày sau khi đã kiểm tra."
        : $"Kiểm tra lại trước {date:dd/MM/yyyy}";

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Xong khi lần bật hoặc tắt gần nhất đã lưu.</summary>
    public Task Saving { get; private set; } = Task.CompletedTask;

    partial void OnIsActiveChanged(bool value)
    {
        if (!_reverting)
        {
            Saving = SaveActiveAsync(value);
        }
    }

    private async Task SaveActiveAsync(bool value)
    {
        if (!await _setActive(this, value))
        {
            _reverting = true;
            IsActive = !value;
            _reverting = false;
        }
    }
}

/// <summary>Một ô của phần thông tin chung.</summary>
public sealed partial class InfoFieldViewModel(string label, string hint, string value, Action changed) : ObservableObject
{
    public string Label { get; } = label;

    public string Hint { get; } = hint;

    [ObservableProperty]
    public partial string Value { get; set; } = value;

    partial void OnValueChanged(string value) => changed();
}
