using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Markup;
using ContentFactory.WritingStyles.Application;
using ContentFactory.WritingStyles.Domain;
using ContentFactory.WritingStyles.Infrastructure;

namespace ContentFactory.WritingStyles.Tests;

public sealed class WritingStyleServiceTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly InMemoryRepository _repository = new();
    private readonly FakeAnalyzer _analyzer = new();
    private readonly FakePages _pages = new();

    private WritingStyleService Service => new(_repository, _analyzer, new ArticleReader(new MarkupConverter()), _pages, new NoModels(), TimeProvider.System);

    [Fact]
    public async Task Names_are_cleaned_required_and_unique_ignoring_case()
    {
        var created = await Service.CreateAsync("  Tư   vấn ", _ct);

        Assert.Equal("Tư vấn", created.Value.Name);
        Assert.Equal(WritingStyleErrors.NameRequired, (await Service.CreateAsync("  ", _ct)).Error);
        Assert.Equal(WritingStyleErrors.NameTooLong, (await Service.CreateAsync(new string('a', 101), _ct)).Error);
        Assert.Equal(WritingStyleErrors.NameTaken, (await Service.CreateAsync("TƯ VẤN", _ct)).Error);
        Assert.Equal("TƯ VẤN", (await Service.RenameAsync(created.Value.Id, "TƯ VẤN", _ct)).Value);
        Assert.Equal(WritingStyleErrors.NotFound, (await Service.RenameAsync(Guid.NewGuid(), "Khác", _ct)).Error);
    }

    [Fact]
    public async Task Samples_are_cleaned_counted_and_titled()
    {
        var style = (await Service.CreateAsync("a", _ct)).Value;

        var sample = (await Service.AddSampleAsync(style.Id, new SampleInput(" ", "## Cách chọn đèn\r\n\r\n\r\n\r\nĐèn 12V rất đẹp.", " "), _ct)).Value;

        Assert.Equal(("Cách chọn đèn", "## Cách chọn đèn\n\nĐèn 12V rất đẹp.", null, true, 7), (sample.Title, sample.Content, sample.Source, sample.Included, sample.WordCount));
        Assert.Equal(WritingStyleErrors.ContentRequired, (await Service.AddSampleAsync(style.Id, new SampleInput("t", " --- ", null), _ct)).Error);
        Assert.Equal(WritingStyleErrors.ContentTooLong, (await Service.AddSampleAsync(style.Id, new SampleInput("t", new string('a', 200_001), null), _ct)).Error);
        Assert.Equal(WritingStyleErrors.NotFound, (await Service.AddSampleAsync(Guid.NewGuid(), new SampleInput("t", "abc", null), _ct)).Error);
        Assert.True((await Service.UpdateSampleAsync(sample.Id, new SampleInput("Mới", "một hai", null), _ct)).IsSuccess);
        Assert.Equal(("Mới", 2), (_repository.Samples[style.Id][0].Title, _repository.Samples[style.Id][0].WordCount));
        Assert.Equal(WritingStyleErrors.NotFound, (await Service.UpdateSampleAsync(Guid.NewGuid(), new SampleInput("t", "abc", null), _ct)).Error);
    }

    [Fact]
    public async Task Guide_is_trimmed_and_limited()
    {
        var style = (await Service.CreateAsync("a", _ct)).Value;

        var saved = await Service.SaveGuideAsync(style.Id, StyleGuide.Empty with { Tone = " ấm áp \r\n" }, _ct);

        Assert.Equal("ấm áp", saved.Value.Tone);
        Assert.Equal("ấm áp", _repository.Styles[0].Guide.Tone);
        Assert.Equal(WritingStyleErrors.FieldTooLong, (await Service.SaveGuideAsync(style.Id, StyleGuide.Empty with { Tone = new string('a', 4_001) }, _ct)).Error);
        Assert.Equal(WritingStyleErrors.NotFound, (await Service.SaveGuideAsync(Guid.NewGuid(), StyleGuide.Empty, _ct)).Error);
    }

    [Fact]
    public async Task Analysis_reads_only_ticked_samples_and_reports_shortened_ones()
    {
        var style = (await Service.CreateAsync("a", _ct)).Value;
        Assert.Equal(WritingStyleErrors.NoSamples, (await Service.AnalyzeAsync(style.Id, Gemini, _ct)).Error);
        await Service.AddSampleAsync(style.Id, new SampleInput("ngắn", "bài ngắn", null), _ct);
        await Service.AddSampleAsync(style.Id, new SampleInput("dài", "MỞ" + new string('a', 20_000) + "KẾT", null), _ct);
        var skipped = (await Service.AddSampleAsync(style.Id, new SampleInput("bỏ", "không gửi", null), _ct)).Value;
        await Service.SetIncludedAsync(skipped.Id, false, _ct);

        var analysis = (await Service.AnalyzeAsync(style.Id, Gemini, _ct)).Value;

        Assert.Equal((2, 1, "thân thiện"), (analysis.SampleCount, analysis.ShortenedCount, analysis.Guide.Tone));
        Assert.Equal("bài ngắn", _analyzer.LastSamples[0]);
        Assert.StartsWith("MỞ", _analyzer.LastSamples[1]);
        Assert.EndsWith("KẾT", _analyzer.LastSamples[1]);
        Assert.InRange(_analyzer.LastSamples[1].Length, 11_000, 12_010);
        Assert.Equal(StyleGuide.Empty, _repository.Styles[0].Guide);
    }

    [Fact]
    public async Task Many_samples_share_the_total_limit_and_ai_errors_are_reported()
    {
        var style = (await Service.CreateAsync("a", _ct)).Value;
        for (var i = 0; i < 10; i++)
        {
            await Service.AddSampleAsync(style.Id, new SampleInput("t", new string('a', 10_000), null), _ct);
        }

        Assert.Equal(10, (await Service.AnalyzeAsync(style.Id, Gemini, _ct)).Value.ShortenedCount);
        Assert.InRange(_analyzer.LastSamples.Sum(s => s.Length), 50_000, 60_100);

        _analyzer.Error = new AiException("Gemini lỗi: 401");
        Assert.Equal("Gemini lỗi: 401", (await Service.AnalyzeAsync(style.Id, Gemini, _ct)).Error.Message);
    }

    [Fact]
    public async Task Links_are_checked_before_loading()
    {
        Assert.Equal("https://f20.vn/den-ngu", (await Service.ReadUrlAsync(" f20.vn/den-ngu ", _ct)).Value.Source);
        foreach (var bad in new[] { "", "không phải link", "file:///c:/a.html", "ftp://a.vn/x", "localhost" })
        {
            Assert.Equal(WritingStyleErrors.UrlInvalid, (await Service.ReadUrlAsync(bad, _ct)).Error);
        }

        Assert.Single(_pages.Loaded);
        _pages.Reply = Result.Failure<ArticlePage>(new Error("x", "Trang trả về lỗi 404."));
        Assert.Equal("Trang trả về lỗi 404.", (await Service.ReadUrlAsync("https://a.vn", _ct)).Error.Message);
    }

    [Fact]
    public async Task Suggestions_need_no_samples_save_nothing_and_report_errors()
    {
        await Service.CreateAsync("a", _ct);
        var brief = new StyleBrief("a", "  xưng em  ", StyleGuide.Empty);

        Assert.Equal("thân thiện", (await Service.SuggestAsync(brief, Gemini, _ct)).Value.Tone);
        Assert.Equal("xưng em", _analyzer.LastBrief!.Description);
        Assert.Equal(StyleGuide.Empty, _repository.Styles[0].Guide);
        Assert.Equal(WritingStyleErrors.BriefTooLong, (await Service.SuggestAsync(brief with { Description = new string('a', 2_001) }, Gemini, _ct)).Error);

        _analyzer.Error = new AiException("Gemini lỗi: 401");
        Assert.Equal("Gemini lỗi: 401", (await Service.SuggestAsync(brief, Gemini, _ct)).Error.Message);
    }
}
