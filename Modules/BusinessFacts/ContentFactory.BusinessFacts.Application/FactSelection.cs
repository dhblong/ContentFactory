using System.Text;
using ContentFactory.BusinessFacts.Domain;

namespace ContentFactory.BusinessFacts.Application;

/// <summary>Những gì của một bài quyết định mục nào được dùng.</summary>
public sealed record ArticleTopic(
    string Title, string? MainKeyword, IReadOnlyList<string> SecondaryKeywords, IReadOnlyList<Guid> Pinned, IReadOnlyList<Guid> Excluded);

/// <param name="Text">Khối chữ đưa vào prompt; trống khi hồ sơ không có gì cho bài này.</param>
/// <param name="TooLong">Mục hợp với bài nhưng không còn chỗ.</param>
/// <param name="Expired">Mục hợp với bài nhưng đã quá ngày kiểm tra lại.</param>
public sealed record ArticleFacts(string Text, IReadOnlyList<FactDto> Used, IReadOnlyList<FactDto> TooLong, IReadOnlyList<FactDto> Expired);

/// <summary>Hồ sơ đã nạp, đủ để chọn mục cho từng bài. Cùng dữ liệu và cùng ngày luôn ra cùng kết quả.</summary>
public sealed record ProfileFacts(string Name, BusinessInfo Info, IReadOnlyList<FactDto> Facts, DateOnly Today)
{
    public const int MaxCharsPerArticle = 6_000;

    private const int NoMatch = int.MaxValue;

    public ArticleFacts Select(ArticleTopic article)
    {
        ArgumentNullException.ThrowIfNull(article);
        var matched = Facts
            .Where(f => f.Data.Active && !article.Excluded.Contains(f.Id))
            .Select(f => (Fact: f, Rank: Rank(f, article)))
            .Where(f => f.Rank != NoMatch)
            .OrderBy(f => f.Rank)
            .Select(f => f.Fact)
            .ToList();
        var text = new StringBuilder(InfoText());
        var used = new List<FactDto>();
        var tooLong = new List<FactDto>();
        foreach (var fact in matched.Where(f => !f.IsExpired(Today)))
        {
            var line = (text.Length == 0 ? "" : "\n") + FactText(fact.Data);
            if (text.Length + line.Length > MaxCharsPerArticle)
            {
                tooLong.Add(fact);
                continue;
            }

            text.Append(line);
            used.Add(fact);
        }

        return new ArticleFacts(text.ToString(), used, tooLong, [.. matched.Where(f => f.IsExpired(Today))]);
    }

    private static int Rank(FactDto fact, ArticleTopic article)
    {
        if (article.Pinned.Contains(fact.Id))
        {
            return 0;
        }

        var phrases = BusinessFactRules.Phrases(fact.Data.UsedFor);
        return phrases.Count == 0 ? 4
            : phrases.Any(p => BusinessFactRules.ContainsPhrase(article.MainKeyword, p)) ? 1
            : phrases.Any(p => BusinessFactRules.ContainsPhrase(article.Title, p)) ? 2
            : phrases.Any(p => article.SecondaryKeywords.Any(k => BusinessFactRules.ContainsPhrase(k, p))) ? 3
            : NoMatch;
    }

    private string InfoText()
    {
        (string Label, string Value)[] lines =
        [
            ("Thương hiệu", Info.Brand),
            ("Bán gì, cho ai", Info.Offer),
            ("Khu vực phục vụ", Info.Area),
            ("Điểm khác biệt", Info.Strengths),
            ("Liên hệ", Info.Contact),
            ("Điều không được viết", Info.Avoid),
        ];
        return string.Join('\n', lines.Where(l => !string.IsNullOrWhiteSpace(l.Value)).Select(l => $"- {l.Label}: {Indent(l.Value)}"));
    }

    private static string FactText(FactInput fact)
    {
        var kind = fact.Kind switch
        {
            FactKind.Product => "Sản phẩm",
            FactKind.Policy => "Chính sách",
            FactKind.Experience => "Kinh nghiệm thực tế",
            _ => "Câu khách hay hỏi",
        };
        return $"- {kind} · {fact.Name}: {Indent(fact.Content)}" + (fact.Link is null ? "" : $"\n  Link: {fact.Link}");
    }

    private static string Indent(string text) => text.Trim().ReplaceLineEndings("\n  ");
}
