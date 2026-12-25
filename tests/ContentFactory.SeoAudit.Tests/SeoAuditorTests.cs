using ContentFactory.SeoAudit.Application;
using ContentFactory.SeoAudit.Domain;
using ContentFactory.SeoAudit.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.SeoAudit.Tests;

public sealed class SeoAuditorTests
{
    private static readonly Uri Url = new("https://a.com/den-ngu");

    private static SeoReport Audit(PageFacts facts, string? keyword) => new SeoAuditor(new StubReader(facts)).Audit(Url, "<html/>", keyword);

    [Fact]
    public void Given_keyword_is_used_and_checks_carry_rule_names()
    {
        var report = Audit(SeoRulesTests.Perfect(), "  đèn ngủ ");

        Assert.Equal("đèn ngủ", report.Keyword);
        Assert.False(report.KeywordIsGuess);
        Assert.Equal(100, report.Score);
        Assert.Equal(SeoReportBand.Good, report.Band);
        Assert.Equal(SeoRules.Version, report.RulesVersion);
        var first = report.Checks[0];
        Assert.Equal(("KW_IN_TITLE", "Từ khóa", "Từ khóa trong title", SeoCheckResult.Pass), (first.Code, first.Group, first.Name, first.Result));
        Assert.Equal(21, report.Checks.Count);
    }

    [Fact]
    public void Lsi_is_scored_only_for_a_given_keyword()
    {
        var facts = SeoRulesTests.Perfect(content: SeoRulesTests.Text(700, 7) + " gỗ óc chó");
        string[] lsi = ["gỗ óc chó", "ánh sáng vàng"];

        var given = new SeoAuditor(new StubReader(facts)).Audit(Url, "<html/>", "đèn ngủ", lsi);
        var guessed = new SeoAuditor(new StubReader(facts)).Audit(Url, "<html/>", null, lsi);

        Assert.Equal(SeoCheckResult.Pass, given.Checks.Single(c => c.Code == "KW_LSI_COVERAGE").Result);
        Assert.Equal(SeoCheckResult.NotApplicable, guessed.Checks.Single(c => c.Code == "KW_LSI_COVERAGE").Result);
    }

    [Fact]
    public void Without_keyword_the_first_h1_is_a_guess()
    {
        var report = Audit(SeoRulesTests.Perfect(h1: ["", "Đèn ngủ gỗ"]), null);

        Assert.Equal("Đèn ngủ gỗ", report.Keyword);
        Assert.True(report.KeywordIsGuess);
        Assert.Equal(SeoCheckResult.Pass, report.Checks.Single(c => c.Code == "KW_IN_TITLE").Result);
    }

    [Fact]
    public void Without_h1_the_title_is_a_guess_and_title_rules_are_skipped()
    {
        var report = Audit(SeoRulesTests.Perfect(h1: []), " ");

        Assert.Equal("Đèn ngủ gỗ đẹp cho phòng ngủ ấm cúng và hiện đại", report.Keyword);
        Assert.True(report.KeywordIsGuess);
        Assert.Equal(SeoCheckResult.NotApplicable, report.Checks.Single(c => c.Code == "KW_IN_TITLE").Result);
    }

    [Fact]
    public void Without_h1_or_title_there_is_no_keyword()
    {
        var report = Audit(SeoRulesTests.Perfect(h1: [], title: null), null);

        Assert.Null(report.Keyword);
        Assert.False(report.KeywordIsGuess);
    }

    [Fact]
    public void A_long_guess_is_cut_to_the_stored_keyword_length()
    {
        var report = Audit(SeoRulesTests.Perfect(h1: [new string('a', 300)]), null);

        Assert.Equal(SeoReport.KeywordMaxLength, report.Keyword!.Length);
    }

    [Theory]
    [InlineData(80, SeoReportBand.Good)]
    [InlineData(79, SeoReportBand.Ok)]
    [InlineData(50, SeoReportBand.Ok)]
    [InlineData(49, SeoReportBand.Bad)]
    public void Score_bands(int score, SeoReportBand band)
    {
        Assert.Equal(band, new SeoReport(null, false, score, 1, []).Band);
    }

    [Fact]
    public void Module_registers_the_auditor()
    {
        // The app supplies the database connection and the clock; the module registers everything else.
        using var provider = new ServiceCollection()
            .AddSingleton<ContentFactory.Persistence.Abstractions.IDbConnectionFactory, NoDatabase>()
            .AddSingleton(TimeProvider.System)
            .AddSeoAuditModule()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

        var report = provider.GetRequiredService<ISeoAuditor>().Audit(Url, "<title>Đèn ngủ</title><h1>Đèn ngủ</h1>", null);

        Assert.Equal("Đèn ngủ", report.Keyword);
        Assert.NotNull(provider.GetRequiredService<ISeoHistory>());
    }

    private sealed class NoDatabase : ContentFactory.Persistence.Abstractions.IDbConnectionFactory
    {
        public Task<System.Data.Common.DbConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Không dùng cơ sở dữ liệu trong test này.");
    }

    private sealed class StubReader(PageFacts facts) : IHtmlFactsReader
    {
        public PageFacts Read(Uri url, string html) => facts;
    }
}
