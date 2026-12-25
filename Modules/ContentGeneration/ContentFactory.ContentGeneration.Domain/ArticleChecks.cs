using System.Text;
using System.Text.RegularExpressions;

namespace ContentFactory.ContentGeneration.Domain;

/// <summary>Kiểm tra bài bằng quy tắc, không gọi AI. Mỗi kết quả là một điều người dùng nên xem lại.</summary>
public static partial class ArticleChecks
{
    public const int MaxTitle = 60;
    public const int MaxMeta = 155;
    private const double WordTolerance = 0.3;
    private const int OpeningWords = 120;
    private const int ShingleWords = 5;
    private const double DuplicateRatio = 0.3;

    /// <summary>Đoạn ngắn hơn mức này không đủ để kết luận là trùng.</summary>
    private const int MinShingles = 30;

    public static IReadOnlyList<string> Inspect(ArticleText article, string? mainKeyword, int? targetWords, bool social)
    {
        ArgumentNullException.ThrowIfNull(article);
        var notes = new List<string>();
        if (!social)
        {
            notes.AddRange(article.Title is null ? ["Thiếu tiêu đề"] : article.Title.Length > MaxTitle ? [$"Tiêu đề dài {article.Title.Length} ký tự"] : []);
            notes.AddRange(article.Meta is null ? ["Thiếu meta description"] : article.Meta.Length > MaxMeta ? [$"Meta dài {article.Meta.Length} ký tự"] : []);
        }

        var words = article.WordCount;
        if (targetWords is { } target && target > 0 && Math.Abs(words - target) > target * WordTolerance)
        {
            notes.Add($"Dài {words} từ, yêu cầu {target}");
        }

        if (!string.IsNullOrWhiteSpace(mainKeyword) && !social)
        {
            if (article.Title is not null && !Contains(article.Title, mainKeyword))
            {
                notes.Add("Tiêu đề thiếu từ khóa chính");
            }

            if (!Contains(string.Join(' ', Words(article.Body).Take(OpeningWords)), mainKeyword))
            {
                notes.Add("Mở bài thiếu từ khóa chính");
            }
        }

        var marks = CountToVerify(article);
        if (marks > 0)
        {
            notes.Add($"{marks} chỗ cần kiểm tra");
        }

        return notes;
    }

    /// <summary>Số dấu [CẦN KIỂM TRA: …] còn trong bài.</summary>
    public static int CountToVerify(ArticleText article)
    {
        ArgumentNullException.ThrowIfNull(article);
        return ToVerify().Count(article.ToMarkdown());
    }

    public static bool Mentions(ArticleText article, string keyword)
    {
        ArgumentNullException.ThrowIfNull(article);
        return Contains(article.ToMarkdown(), keyword);
    }

    /// <summary>Với mỗi bài trùng tiêu đề hoặc trùng nhiều câu chữ: vị trí của bài giống nó nhất.</summary>
    public static IReadOnlyDictionary<int, int> FindDuplicates(IReadOnlyList<ArticleText> articles)
    {
        ArgumentNullException.ThrowIfNull(articles);
        var result = new Dictionary<int, int>();
        foreach (var same in articles.Select((a, i) => (Title: a.Title is null ? "" : Normalize(a.Title), Index: i)).Where(t => t.Title.Length > 0).GroupBy(t => t.Title).Where(g => g.Count() > 1))
        {
            var indexes = same.Select(t => t.Index).ToList();
            indexes.ForEach(i => result[i] = indexes.First(other => other != i));
        }

        var shingles = articles.Select(Shingles).ToList();
        var owners = new Dictionary<int, List<int>>();
        for (var i = 0; i < articles.Count; i++)
        {
            foreach (var shingle in shingles[i])
            {
                (owners.TryGetValue(shingle, out var list) ? list : owners[shingle] = []).Add(i);
            }
        }

        for (var i = 0; i < articles.Count; i++)
        {
            if (result.ContainsKey(i) || shingles[i].Count < MinShingles)
            {
                continue;
            }

            var best = shingles[i].SelectMany(s => owners[s]).Where(other => other != i && shingles[other].Count >= MinShingles)
                .CountBy(other => other)
                .Select(c => (Other: c.Key, Ratio: (double)c.Value / Math.Min(shingles[i].Count, shingles[c.Key].Count)))
                .DefaultIfEmpty((Other: -1, Ratio: 0))
                .MaxBy(c => c.Ratio);
            if (best.Ratio >= DuplicateRatio)
            {
                result[i] = best.Other;
            }
        }

        return result;
    }

    private static HashSet<int> Shingles(ArticleText article)
    {
        var words = Words(article.Body).ToArray();
        var set = new HashSet<int>();
        for (var i = 0; i + ShingleWords <= words.Length; i++)
        {
            set.Add(string.Join(' ', words, i, ShingleWords).GetHashCode(StringComparison.Ordinal));
        }

        return set;
    }

    private static bool Contains(string text, string keyword) => $" {Normalize(text)} ".Contains($" {Normalize(keyword)} ", StringComparison.Ordinal);

    private static string Normalize(string text) => string.Join(' ', Words(text));

    private static IEnumerable<string> Words(string text) =>
        Word().Matches(text.Normalize(NormalizationForm.FormC).ToLowerInvariant()).Select(m => m.Value);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\[\s*CẦN KIỂM TRA", RegexOptions.IgnoreCase)]
    private static partial Regex ToVerify();
}
