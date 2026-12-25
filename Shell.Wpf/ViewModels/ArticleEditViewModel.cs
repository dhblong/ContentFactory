using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Form sửa một bài đã lưu; chủ đề nhập tay cũng thêm kế hoạch được ở đây.</summary>
public sealed partial class ArticleEditViewModel : ObservableObject
{
    private readonly Guid _topicId;

    public ArticleEditViewModel(TopicItemViewModel topic)
    {
        _topicId = topic.Id;
        Title = topic.Text;
        Intent = topic.Plan?.Intent ?? CampaignArticleIntent.Learn;
        WordCount = topic.Plan?.WordCount ?? ArticleDefaults.WordCount(Intent);
        MainKeyword = topic.Plan?.MainKeyword;
        SecondaryKeywords = string.Join(Environment.NewLine, topic.Plan?.SecondaryKeywords ?? []);
        Reader = topic.Plan?.Reader;
        Notes = topic.Plan?.Notes;
    }

    public IReadOnlyList<KeyValuePair<CampaignArticleIntent, string>> IntentOptions => DisplayNames.IntentOptions;

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    public partial CampaignArticleIntent Intent { get; set; }

    [ObservableProperty]
    public partial int WordCount { get; set; }

    [ObservableProperty]
    public partial string? MainKeyword { get; set; }

    /// <summary>Mỗi dòng một từ.</summary>
    [ObservableProperty]
    public partial string SecondaryKeywords { get; set; }

    [ObservableProperty]
    public partial string? Reader { get; set; }

    [ObservableProperty]
    public partial string? Notes { get; set; }

    partial void OnIntentChanged(CampaignArticleIntent oldValue, CampaignArticleIntent newValue)
    {
        if (WordCount == ArticleDefaults.WordCount(oldValue))
        {
            WordCount = ArticleDefaults.WordCount(newValue);
        }
    }

    public ArticleInput ToInput() =>
        new(Title, new ArticlePlanDto(MainKeyword, SecondaryKeywords.Split('\n', StringSplitOptions.TrimEntries), Intent, Reader, WordCount, Notes), _topicId);
}
