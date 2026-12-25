using System.Runtime.CompilerServices;
using ContentFactory.Ai;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Application;

/// <summary>Một bài AI đề xuất; <see cref="Index"/> là vị trí trong danh sách gồm các bài đã biết rồi tới các bài mới theo thứ tự trả về.</summary>
/// <param name="Keywords">Vị trí của từ khóa trong danh sách đã gửi.</param>
public sealed record PlannedArticle(int Index, bool IsNew, string Title, CampaignArticleIntent Intent, string Reader, IReadOnlyList<int> Keywords);

public sealed record ArticlePlanLot(int Number, int Total, IReadOnlyList<PlannedArticle> Articles, string? Error);

/// <summary>Trả lời của AI cho một lô. <see cref="Known"/>: vị trí bài đã biết, null là bài mới.</summary>
public sealed record ArticleSuggestion(int? Known, string Title, CampaignArticleIntent Intent, string Reader, IReadOnlyList<int> Keywords);

public interface IArticlePlanner
{
    /// <exception cref="AiException">AI lỗi hoặc trả lời không dùng được.</exception>
    Task<IReadOnlyList<ArticleSuggestion>> SuggestAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> knownArticles, string titleStyle, AiModelChoice model, CancellationToken ct);
}

public interface IArticlePlanningService
{
    IReadOnlyList<AiModelChoice> ListAiModels();

    /// <summary>
    /// Nhờ AI chia từ khóa thành từng bài, 250 từ một lần; lô sau biết các bài của lô trước. Không lưu gì.
    /// Mỗi từ thuộc nhiều nhất một bài. Lô lỗi có <see cref="ArticlePlanLot.Error"/> và các lô sau vẫn chạy.
    /// </summary>
    /// <param name="titleStyle">Quy tắc văn phong cho tiêu đề gợi ý; trống khi chiến dịch chưa có văn phong.</param>
    IAsyncEnumerable<ArticlePlanLot> PlanAsync(IReadOnlyList<string> keywords, IReadOnlyList<string> knownArticles, string titleStyle, AiModelChoice model, CancellationToken ct);
}

public static class ArticleDefaults
{
    public static int WordCount(CampaignArticleIntent intent) => intent switch
    {
        CampaignArticleIntent.Ideas => 1_200,
        CampaignArticleIntent.Buy => 800,
        _ => 1_500,
    };
}

public sealed class ArticlePlanningService(IArticlePlanner planner, IEnabledAiModels models) : IArticlePlanningService
{
    public const int LotSize = 250;

    public IReadOnlyList<AiModelChoice> ListAiModels() => models.ListEnabled();

    public async IAsyncEnumerable<ArticlePlanLot> PlanAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> knownArticles, string titleStyle, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(knownArticles);
        var titles = knownArticles.ToList();
        var total = (keywords.Count + LotSize - 1) / LotSize;
        var number = 0;
        foreach (var lot in keywords.Chunk(LotSize))
        {
            ct.ThrowIfCancellationRequested();
            var start = number * LotSize;
            IReadOnlyList<PlannedArticle> articles = [];
            string? error = null;
            try
            {
                articles = Merge(await planner.SuggestAsync(lot, titles, titleStyle, model, ct), titles, lot.Length, start);
            }
            catch (AiException ex)
            {
                error = ex.Message;
            }

            yield return new ArticlePlanLot(++number, total, articles, error);
        }
    }

    /// <summary>Gộp bài trùng tiêu đề, bỏ từ bị xếp vào hai bài và bài không còn từ nào; thêm tiêu đề mới vào <paramref name="titles"/>.</summary>
    private static List<PlannedArticle> Merge(IReadOnlyList<ArticleSuggestion> suggestions, List<string> titles, int lotSize, int start)
    {
        var groups = new List<(int? Known, string Title, ArticleSuggestion First, HashSet<int> Keywords)>();
        foreach (var suggestion in suggestions)
        {
            var title = string.Join(' ', suggestion.Title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            title = title.Length > Campaign.MaxTopicLength ? title[..Campaign.MaxTopicLength].TrimEnd() : title;
            var known = suggestion.Known is { } k && k >= 0 && k < titles.Count ? k : FindTitle(titles, title);
            if (known is null && title.Length == 0)
            {
                continue;
            }

            var numbers = suggestion.Keywords.Where(n => n >= 0 && n < lotSize);
            var same = groups.FindIndex(g => known is not null ? g.Known == known : g.Known is null && SameTitle(g.Title, title));
            if (same >= 0)
            {
                groups[same].Keywords.UnionWith(numbers);
            }
            else
            {
                groups.Add((known, title, suggestion, [.. numbers]));
            }
        }

        // AI xếp một từ vào hai bài: để người dùng quyết, không chọn bừa.
        var contested = groups.SelectMany(g => g.Keywords).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var result = new List<PlannedArticle>();
        foreach (var (known, title, first, numbers) in groups)
        {
            List<int> own = [.. numbers.Where(n => !contested.Contains(n)).Order().Select(n => n + start)];
            if (own.Count == 0)
            {
                continue;
            }

            var reader = first.Reader.Trim();
            reader = reader.Length > ArticlePlan.MaxReaderLength ? reader[..ArticlePlan.MaxReaderLength].TrimEnd() : reader;
            result.Add(new PlannedArticle(known ?? titles.Count, known is null, known is { } index ? titles[index] : title, first.Intent, reader, own));
            if (known is null)
            {
                titles.Add(title);
            }
        }

        return result;
    }

    private static int? FindTitle(List<string> titles, string title) =>
        titles.FindIndex(t => SameTitle(t, title)) is var index and >= 0 ? index : null;

    private static bool SameTitle(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
