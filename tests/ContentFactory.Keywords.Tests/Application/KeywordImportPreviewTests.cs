using ContentFactory.Keywords.Application;
using ContentFactory.Keywords.Application.Contracts;
using ContentFactory.Keywords.Domain;
using Xunit;

namespace ContentFactory.Keywords.Tests.Application;

public sealed class KeywordImportPreviewTests
{
    private static readonly IReadOnlySet<string> NoExisting = new HashSet<string>();

    private static (string, KeywordMetrics?, SearchStats?) Item(string text, KeywordMetrics? metrics = null) => (text, metrics, null);

    [Fact]
    public void Build_dedupes_by_key_keeping_first()
    {
        var result = KeywordImportPreview.Build([Item("Đèn Ngủ"), Item("đe\u0300n  ngủ"), Item("đèn bàn")], NoExisting, null);

        Assert.Equal(["Đèn Ngủ", "đèn bàn"], result.Select(c => c.Text));
        Assert.All(result, c => Assert.Equal(CandidateStatus.New, c.Status));
    }

    [Fact]
    public void Build_marks_existing_invalid_and_merged()
    {
        var existing = new HashSet<string> { KeywordText.Key("đèn bàn") };
        var lookup = new KeywordMetricsLookup(
            new Dictionary<string, KeywordMetrics> { [KeywordText.Key("đèn ngủ")] = new(500, Competition.Low, 10, null, null) },
            new Dictionary<string, string> { [KeywordText.Key("den ngu")] = "đèn ngủ" });

        var result = KeywordImportPreview.Build(
            [Item("đèn bàn"), Item(new string('x', 81)), Item("den ngu"), Item("đèn ngủ")], existing, lookup);

        Assert.Equal(CandidateStatus.Existing, result[0].Status);
        Assert.Equal(CandidateStatus.Invalid, result[1].Status);
        Assert.Equal(new string('x', 81), result[1].Text);
        Assert.Equal(CandidateStatus.Merged, result[2].Status);
        Assert.Equal("đèn ngủ", result[2].MergedInto);
        Assert.Equal(KeywordMetrics.Empty, result[2].Metrics);
        Assert.Equal(CandidateStatus.New, result[3].Status);
        Assert.Equal(500, result[3].Metrics.AvgMonthlySearches);
        Assert.True(result[2].Selectable);
        Assert.False(result[0].Selectable);
    }

    [Fact]
    public void Build_prefers_item_metrics_over_lookup()
    {
        var lookup = new KeywordMetricsLookup(
            new Dictionary<string, KeywordMetrics> { [KeywordText.Key("đèn")] = new(1, null, null, null, null) },
            new Dictionary<string, string>());

        var result = KeywordImportPreview.Build([Item("đèn", new KeywordMetrics(900, null, null, null, null))], NoExisting, lookup);

        Assert.Equal(900, result[0].Metrics.AvgMonthlySearches);
    }

    [Fact]
    public void Build_without_lookup_leaves_metrics_empty()
    {
        var result = KeywordImportPreview.Build([Item("đèn")], NoExisting, null);

        Assert.Equal(KeywordMetrics.Empty, result[0].Metrics);
    }

    [Fact]
    public void Build_marks_strange_keywords_but_keeps_them_selectable()
    {
        var existing = new HashSet<string> { KeywordText.Key("site:cu.vn") };

        var result = KeywordImportPreview.Build(
            [Item("site:abc.vn"), Item("site:cu.vn"), Item("@" + new string('x', 81)), Item("đèn 12v")], existing, null);

        Assert.Equal(
            [CandidateStatus.Strange, CandidateStatus.Existing, CandidateStatus.Invalid, CandidateStatus.New],
            result.Select(c => c.Status));
        Assert.True(result[0].Selectable);
    }
}
