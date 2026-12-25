using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Một bài (× biến thể) trong tab "Bài đã viết".</summary>
public sealed partial class WrittenItemViewModel(ArticleJob job, string label, string fileName, ArticleRecord? record) : ObservableObject
{
    public ArticleJob Job { get; } = job;

    public string Label { get; } = label;

    public string FileName { get; } = fileName;

    /// <summary>Dấu của bộ quy tắc hiện tại, để biết điểm có còn đúng quy tắc không.</summary>
    public string? GuideHash { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(HasContent), nameof(IsFailed), nameof(WarningText), nameof(NeedsLook), nameof(DecisionText), nameof(ReviewDetails))]
    public partial ArticleRecord? Record { get; set; } = record;

    /// <summary>Điều nên xem lại, do app tự kiểm tra.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningText), nameof(NeedsLook))]
    public partial IReadOnlyList<string> Notes { get; set; } = [];

    /// <summary>Được chọn để viết thử.</summary>
    [ObservableProperty]
    public partial bool IsTrial { get; set; }

    /// <summary>Dưới điểm này là cần xem.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningText), nameof(NeedsLook))]
    public partial int Threshold { get; set; }

    /// <summary>"Đang chấm…", "Đang sửa…"; null khi không có gì đang chạy.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial string? Activity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningText), nameof(NeedsLook))]
    public partial string? ReviewError { get; set; }

    public ArticleStatus? Status => Record?.Status;

    public WrittenArticle? Current => Record?.Current;

    public ArticleReview Review => Record?.Review ?? ArticleReview.None;

    public bool HasContent => Current is not null;

    public bool IsFailed => Status == ArticleStatus.Failed;

    public bool IsPending => HasContent && Review.Decision == ReviewDecision.Pending;

    public bool IsPromptChanged => Current is { } current && current.PromptHash != Job.PromptHash;

    public bool IsScoreStale => Review.Score is { } score && GuideHash is not null && score.GuideHash != GuideHash;

    public bool IsBelowThreshold => Review.Score is { } score && score.Points < Threshold;

    public bool NeedsLook => WarningText is not null;

    /// <summary>Thứ tự nên duyệt: cần kiểm tra số liệu, dưới ngưỡng, trùng bài khác, còn lại.</summary>
    public int Priority =>
        Current is null ? 4
        : Current.ToVerify > 0 || Review.Score?.Claims.Count > 0 ? 0
        : IsBelowThreshold ? 1
        : Notes.Any(n => n.StartsWith(ArticleNotes.Duplicate, StringComparison.Ordinal)) ? 2
        : 3;

    public string StatusText => Activity ?? Status switch
    {
        null => "Chưa viết",
        ArticleStatus.Waiting => HasContent ? "Chờ viết lại" : "Chờ viết",
        ArticleStatus.Writing => "Đang viết…",
        ArticleStatus.Failed => HasContent ? "Lỗi khi viết lại" : "Lỗi",
        _ => string.Create(KeywordRowViewModel.Vietnamese, $"Xong · {Current?.Words:N0} từ") + (Review.Score is { } score ? $" · {score.Points} điểm" : ""),
    };

    public string? DecisionText => Review.Decision switch
    {
        ReviewDecision.Approved => "Đã duyệt",
        ReviewDecision.Returned => $"Trả lại: {Review.Note}",
        _ => null,
    };

    public string? ReviewDetails => Review.Score is { } score ? StyleReviewText.Details(score) : null;

    public string? WarningText
    {
        get
        {
            var parts = new List<string>();
            if (IsFailed && Record!.Error is { } error)
            {
                parts.Add(error);
            }

            if (ReviewError is not null)
            {
                parts.Add($"Chưa chấm được: {ReviewError}");
            }

            if (IsBelowThreshold)
            {
                parts.Add($"Văn phong dưới ngưỡng {Threshold}");
            }

            if (Review.Score?.Claims.Count is > 0 and var claims)
            {
                parts.Add($"{claims} câu có số liệu cần kiểm tra");
            }

            if (HasContent)
            {
                parts.AddRange(Notes);
            }

            if (IsPromptChanged)
            {
                parts.Add("Prompt đã đổi");
            }

            if (IsScoreStale)
            {
                parts.Add("Chấm theo quy tắc cũ");
            }

            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    public static string Describe(WrittenArticle article)
    {
        ArgumentNullException.ThrowIfNull(article);
        var vi = KeywordRowViewModel.Vietnamese;
        var time = DateTime.SpecifyKind(article.CreatedAt, DateTimeKind.Utc).ToLocalTime();
        if (article.Source == ArticleSource.Edited)
        {
            return string.Create(vi, $"Bạn sửa lúc {time:HH:mm dd/MM/yyyy}");
        }

        var cost = article.InputPrice is { } input && article.OutputPrice is { } output
            ? string.Create(vi, $" · {((article.InputTokens * input) + (article.OutputTokens * output)) / 1_000_000m:0.####} USD")
            : "";
        return string.Create(vi, $"{article.AiName} ({article.Model}) · {article.InputTokens + article.OutputTokens:N0} token{(article.TokensEstimated ? " (ước tính)" : "")}{cost} · {time:HH:mm dd/MM/yyyy}")
            + (article.Attempts > 1 ? $" · gọi AI {article.Attempts} lần" : "");
    }
}

/// <summary>Một phiên bản của bài đang đọc.</summary>
public sealed record WrittenVersionOption(string Name, WrittenArticle Article)
{
    public static WrittenVersionOption From(WrittenArticle article, int current) => new(
        $"Bản {article.Number}" + article.Source switch
        {
            ArticleSource.Revised => " · AI sửa",
            ArticleSource.Reworked => " · viết lại theo ghi chú",
            ArticleSource.Edited => " · bạn sửa",
            _ => "",
        } + (article.Number == current ? " (đang dùng)" : ""),
        article);
}
