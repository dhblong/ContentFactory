using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed record TopicItemViewModel(Guid Id, string Text, int Number, ArticlePlanDto? Plan = null, TopicFactsDto? Facts = null)
{
    /// <summary>Intent, độ dài và từ khóa; null khi là chủ đề nhập tay chưa có kế hoạch.</summary>
    public string? SummaryText { get; } = Plan is null
        ? null
        : string.Create(KeywordRowViewModel.Vietnamese, $"{DisplayNames.Of(Plan.Intent)} · {Plan.WordCount:N0} từ")
            + (Plan.MainKeyword is null ? "" : $" · {Plan.MainKeyword}")
            + (Plan.SecondaryKeywords.Count == 0 ? "" : $" + {Plan.SecondaryKeywords.Count} từ phụ")
            + (Plan.Reader is null ? "" : $" · {Plan.Reader}");
}
