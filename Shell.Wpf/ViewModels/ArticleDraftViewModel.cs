using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class ArticleWordViewModel(string text, long? volume) : ObservableObject
{
    public string Text { get; } = text;

    public long? Volume { get; } = volume;

    public string Label { get; } = volume is null ? text : string.Create(KeywordRowViewModel.Vietnamese, $"{text} ({volume:N0})");

    /// <summary>Đang tick để chuyển sang bài khác.</summary>
    [ObservableProperty]
    public partial bool IsPicked { get; set; }

    public override string ToString() => Label;
}

/// <summary>Một bài trong bước xem trước; mục "Chưa xếp được" cũng là một mục như vậy nhưng không lưu được.</summary>
public sealed partial class ArticleDraftViewModel : ObservableObject
{
    private readonly Func<string, string?> _usedIn;
    private readonly string? _notes;
    private ArticleWordViewModel? _main;
    private bool _mainChosen;

    public ArticleDraftViewModel(string title, CampaignArticleIntent intent, string? reader, Func<string, string?> usedIn)
    {
        _usedIn = usedIn;
        Title = title;
        Intent = intent;
        Reader = reader;
        WordCount = ArticleDefaults.WordCount(intent);
    }

    /// <summary>Bài đã lưu trong chiến dịch được AI bổ sung từ khóa.</summary>
    public ArticleDraftViewModel(TopicItemViewModel topic, PlannedArticle suggested, Func<string, ArticleWordViewModel> word, Func<string, string?> usedIn)
        : this(topic.Text, topic.Plan?.Intent ?? suggested.Intent, topic.Plan is null ? suggested.Reader : topic.Plan.Reader, usedIn)
    {
        TopicId = topic.Id;
        if (topic.Plan is { } plan)
        {
            WordCount = plan.WordCount;
            _notes = plan.Notes;
            if (plan.MainKeyword is { } main)
            {
                AddWords([word(main)]);
                _mainChosen = true;
            }

            AddWords(plan.SecondaryKeywords.Select(word));
        }
    }

    public static ArticleDraftViewModel NewUnassigned() =>
        new("Chưa xếp được", CampaignArticleIntent.Learn, null, _ => null) { IsUnassigned = true, IsChecked = false };

    public Guid? TopicId { get; }

    public bool IsExisting => TopicId is not null;

    public bool IsUnassigned { get; private init; }

    public bool IsArticle => !IsUnassigned;

    public ObservableCollection<ArticleWordViewModel> Words { get; } = [];

    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;

    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    public partial CampaignArticleIntent Intent { get; set; }

    [ObservableProperty]
    public partial string? Reader { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    public partial int WordCount { get; set; }

    /// <summary>ComboBox gán null khi danh sách từ đổi; bỏ qua để không mất lựa chọn.</summary>
    public ArticleWordViewModel? MainWord
    {
        get => _main;
        set
        {
            if (value is not null && value != _main && Words.Contains(value))
            {
                _mainChosen = true;
                SetMain(value);
            }
        }
    }

    public long Volume => Words.Sum(w => w.Volume ?? 0);

    public string SummaryText => IsUnassigned
        ? string.Create(KeywordRowViewModel.Vietnamese, $"{Words.Count:N0} từ · {Volume:N0} lượt/tháng")
        : string.Create(KeywordRowViewModel.Vietnamese, $"{DisplayNames.Of(Intent)} · {WordCount:N0} từ · {Words.Count:N0} từ khóa · {Volume:N0} lượt/tháng")
            + (IsExisting ? " · bổ sung vào bài đã có" : "");

    public string? Warning => IsArticle && _main is { } main && _usedIn(main.Text) is { } campaign
        ? $"Từ khóa chính đã có trong chiến dịch \"{campaign}\""
        : null;

    // Đổi intent thì đổi theo độ dài mặc định, trừ khi người dùng đã tự nhập độ dài.
    partial void OnIntentChanged(CampaignArticleIntent oldValue, CampaignArticleIntent newValue)
    {
        if (WordCount == ArticleDefaults.WordCount(oldValue))
        {
            WordCount = ArticleDefaults.WordCount(newValue);
        }
    }

    public void AddWords(IEnumerable<ArticleWordViewModel> words)
    {
        foreach (var word in words)
        {
            word.IsPicked = false;
            Words.Add(word);
        }

        AfterWordsChanged();
    }

    public void RemoveWords(IEnumerable<ArticleWordViewModel> words)
    {
        foreach (var word in words)
        {
            Words.Remove(word);
        }

        AfterWordsChanged();
    }

    public ArticleInput ToInput() => new(
        Title, new ArticlePlanDto(_main?.Text, [.. Words.Where(w => w != _main).Select(w => w.Text)], Intent, Reader, WordCount, _notes), TopicId);

    private void AfterWordsChanged()
    {
        if (_main is null || !Words.Contains(_main))
        {
            _mainChosen = false;
        }

        if (!_mainChosen)
        {
            SetMain(Words.MaxBy(w => w.Volume ?? -1));
        }

        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void SetMain(ArticleWordViewModel? word)
    {
        _main = word;
        OnPropertyChanged(nameof(MainWord));
        OnPropertyChanged(nameof(Warning));
    }
}

public enum MoveKind
{
    ToArticle,
    ToNewArticle,
    ToUnassigned,
}

public sealed record MoveTarget(MoveKind Kind, string Name, ArticleDraftViewModel? Draft = null);
