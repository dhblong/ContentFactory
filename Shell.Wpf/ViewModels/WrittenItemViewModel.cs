using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một bài (× biến thể) trong tab "Bài đã viết".</summary>
public sealed partial class WrittenItemViewModel(ArticleJob job, string label, string fileName, ArticleRecord? record) : ObservableObject
{
    public ArticleJob Job { get; } = job;

    public string Label { get; } = label;

    public string FileName { get; } = fileName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Status), nameof(StatusText), nameof(Current), nameof(HasContent), nameof(IsFailed), nameof(IsPromptChanged), nameof(WarningText), nameof(NeedsLook), nameof(InfoText))]
    public partial ArticleRecord? Record { get; set; } = record;

    /// <summary>Điều nên xem lại, do app tự kiểm tra.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningText), nameof(NeedsLook))]
    public partial IReadOnlyList<string> Notes { get; set; } = [];

    /// <summary>Được chọn để viết thử.</summary>
    [ObservableProperty]
    public partial bool IsTrial { get; set; }

    public ArticleStatus? Status => Record?.Status;

    public WrittenArticle? Current => Record?.Current;

    public bool HasContent => Current is not null;

    public bool IsFailed => Status == ArticleStatus.Failed;

    public bool IsPromptChanged => Current is { } current && current.PromptHash != Job.PromptHash;

    public bool NeedsLook => IsFailed || WarningText is not null;

    public string StatusText => Status switch
    {
        null => "Chưa viết",
        ArticleStatus.Waiting => HasContent ? "Chờ viết lại" : "Chờ viết",
        ArticleStatus.Writing => "Đang viết…",
        ArticleStatus.Failed => HasContent ? "Lỗi khi viết lại" : "Lỗi",
        _ => string.Create(KeywordRowViewModel.Vietnamese, $"Xong · {Current?.Words:N0} từ"),
    };

    public string? WarningText
    {
        get
        {
            List<string> parts = [.. IsFailed && Record!.Error is { } error ? [error] : Array.Empty<string>(), .. HasContent ? Notes : [], .. IsPromptChanged ? ["Prompt đã đổi"] : Array.Empty<string>()];
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    public string? InfoText => Current is null ? null : Describe(Current);

    public static string Describe(WrittenArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);
        var vi = KeywordRowViewModel.Vietnamese;
        var time = DateTime.SpecifyKind(article.CreatedAt, DateTimeKind.Utc).ToLocalTime();
        var cost = article.InputPrice is { } input && article.OutputPrice is { } output
            ? string.Create(vi, $" · {((article.InputTokens * input) + (article.OutputTokens * output)) / 1_000_000m:0.####} USD")
            : "";
        return string.Create(vi, $"{article.AiName} ({article.Model}) · {article.InputTokens + article.OutputTokens:N0} token{(article.TokensEstimated ? " (ước tính)" : "")}{cost} · {time:HH:mm dd/MM/yyyy}")
            + (article.Attempts > 1 ? $" · gọi AI {article.Attempts} lần" : "");
    }
}

/// <summary>Một phiên bản của bài đang đọc.</summary>
public sealed record WrittenVersionOption(string Name, WrittenArticle Article);
