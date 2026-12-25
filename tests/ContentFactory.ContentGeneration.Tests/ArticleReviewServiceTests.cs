using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.ContentGeneration.Tests;

public sealed class ArticleReviewServiceTests
{
    private static readonly AiModelChoice Model = new("Chấm", AiKind.OpenAI, "k", "judge", "", true, 1, 2);
    private static readonly ReviewGuide Guide = new([new(StyleAspect.Address, "Xưng mình, gọi bạn"), new(StyleAspect.Headings, "Tiêu đề ngắn")], "Mình thử rồi.");
    private static readonly Guid Campaign = Guid.NewGuid();

    private const string Bad = """{"aspects":[{"id":"Address","verdict":"wrong","issues":[{"quote":"Quý khách nên chọn đèn ngủ","fix":"Đổi thành bạn"}]},{"id":"Headings","verdict":"met"}],"claims":["Giá 200.000 đồng"]}""";
    private const string StillBad = """{"aspects":[{"id":"Address","verdict":"wrong","issues":[{"quote":"Bạn nên chọn","fix":"x"}]},{"id":"Headings","verdict":"met"}],"claims":[]}""";
    private const string Perfect = """{"aspects":[{"id":"Address","verdict":"met"},{"id":"Headings","verdict":"met"}],"claims":[]}""";
    private const string Original = "Quý khách nên chọn đèn ngủ ánh sáng vàng. Giá 200.000 đồng. [CẦN KIỂM TRA: bảo hành]";
    private const string Fixed = "# Đèn ngủ\nMeta description: mô tả\n\nBạn nên chọn đèn ngủ ánh sáng vàng. Giá 200.000 đồng. [CẦN KIỂM TRA: bảo hành]";

    private readonly MemoryRepository _repository = new();
    private readonly QueueAi _ai = new();
    private readonly ArticleReviewService _service;
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public ArticleReviewServiceTests() => _service = new ArticleReviewService(_repository, _ai, new JumpingClock());

    [Fact]
    public async Task Bad_article_is_revised_once_and_the_better_version_is_used()
    {
        var article = await SeedAsync();
        _ai.Replies(Bad, Fixed, Perfect);

        var end = await ReviewAsync(article);

        var after = await OnlyAsync();
        Assert.Equal(WritingEnd.Finished, end.End);
        Assert.Equal((2, ArticleSource.Revised, 100, true), (after.Current!.Number, after.Current.Source, after.Review.Score!.Points, after.Review.AutoRevised));
        Assert.Contains("Đổi thành bạn", _ai.Calls[1].User);
        Assert.Equal(3 * 1100, _repository.Spend.Tokens);
        Assert.False(_service.NeedsReview(after, 100));
        Assert.Equal("Chấm", _repository.Review.AiName);
    }

    [Theory]
    [InlineData(Fixed, StillBad)]
    [InlineData("# Đèn\nMeta description: m\n\nBạn nên chọn loại ánh sáng vàng nhé. Giá 200.000 đồng. [CẦN KIỂM TRA: bảo hành] rồi mua.", Perfect)]
    [InlineData("# Đèn ngủ\nMeta description: m\n\nBạn nên chọn đèn ngủ ánh sáng vàng. Giá 200.000 đồng. Bảo hành 12 tháng.", Perfect)]
    [InlineData("# Đèn ngủ\nMeta description: m\n\nBạn chọn đèn ngủ. [CẦN KIỂM TRA: bảo hành]", Perfect)]
    public async Task Revision_that_is_not_better_or_loses_something_is_kept_aside(string revision, string secondVerdict)
    {
        var article = await SeedAsync();
        _ai.Replies(Bad, revision, secondVerdict);

        await ReviewAsync(article);

        var after = await OnlyAsync();
        Assert.Equal((1, 33, true), (after.Current!.Number, after.Review.Score!.Points, after.Review.AutoRevised));
        Assert.Equal(2, (await _repository.ListVersionsAsync(Campaign, after.Job.Key, _ct)).Count);
        Assert.False(_service.NeedsReview(after, 80));
    }

    [Fact]
    public async Task Invented_quotes_are_dropped_and_wrong_without_proof_becomes_slight()
    {
        var article = await SeedAsync();
        _ai.Replies("""Đây là kết quả: {"aspects":[{"id":"address","verdict":"wrong","issues":[{"quote":"Câu này AI bịa ra","fix":"x"}]},{"id":"Headings","verdict":"met"}],"claims":["Giá 200.000 đồng","Bảo hành trọn đời"]}""");

        await ReviewAsync(article, threshold: 0);

        var score = (await OnlyAsync()).Review.Score!;
        Assert.Equal((StyleVerdict.Slight, 0), (score.Findings[0].Verdict, score.Findings[0].Issues.Count));
        Assert.Equal(67, score.Points);
        Assert.Equal(["Giá 200.000 đồng"], score.Claims);
        Assert.Single(_ai.Calls);
    }

    [Fact]
    public async Task Claims_given_in_the_request_are_not_flagged_and_social_posts_skip_headings()
    {
        var article = await SeedAsync(brief: "Giá 200.000 đồng cho mẫu A", social: true);
        _ai.Replies("""{"aspects":[{"id":"Address","verdict":"met"}],"claims":["Giá 200.000 đồng"]}""");

        await ReviewAsync(article);

        var score = (await OnlyAsync()).Review.Score!;
        Assert.Equal((100, 1, 0), (score.Points, score.Findings.Count, score.Claims.Count));
        Assert.DoesNotContain("Headings\":\"Tiêu đề", _ai.Calls[0].User);
    }

    [Fact]
    public async Task Unreadable_verdict_is_asked_once_more_then_reported_without_a_score()
    {
        var article = await SeedAsync();
        _ai.Replies("xin lỗi", """{"aspects":[{"id":"Address","verdict":"met"}]}""");
        var events = new List<WritingEvent>();

        await ReviewAsync(article, events: events);

        Assert.Contains(events.OfType<ReviewProgress>(), p => p.Error is not null && p.Error.Contains("không đúng dạng"));
        var after = await OnlyAsync();
        Assert.Null(after.Review.Score);
        Assert.Equal(ArticleStatus.Done, after.Status);
        Assert.True(_service.NeedsReview(after, 80));
    }

    [Fact]
    public async Task Cost_cap_covers_reviewing()
    {
        var article = await SeedAsync();
        _repository.Spend = new WritingSpend(9_000, 0, 0);

        var end = await ReviewAsync(article, new WritingSettings(null, 1, null, 9_500));

        Assert.Equal(WritingEnd.CapReached, end.End);
        Assert.Empty(_ai.Calls);
    }

    [Fact]
    public async Task Decision_made_during_a_revision_wins()
    {
        var article = await SeedAsync();
        _ai.Replies(Bad, Fixed, Perfect);
        _ai.Before = async call =>
        {
            if (call == 2)
            {
                Assert.True(await _service.DecideAsync(Campaign, article.Job.Key, 1, ReviewDecision.Approved, null, _ct));
            }
        };

        await ReviewAsync(article);

        var after = await OnlyAsync();
        Assert.Equal((1, ReviewDecision.Approved), (after.Current!.Number, after.Review.Decision));
    }

    [Fact]
    public async Task Edited_text_is_a_new_undecided_version_that_ai_never_revises()
    {
        var article = await SeedAsync();
        await _service.DecideAsync(Campaign, article.Job.Key, 1, ReviewDecision.Approved, null, _ct);

        var saved = await _service.EditAsync(Campaign, article.Job.Key, article.Current!, " Đèn ngủ ", "", "Quý khách nên chọn đèn ngủ này", _ct);

        Assert.Equal((2, ArticleSource.Edited, "Đèn ngủ", (string?)null), (saved!.Number, saved.Source, saved.Title, saved.Meta));
        var after = await OnlyAsync();
        Assert.Equal(ReviewDecision.Pending, after.Review.Decision);
        Assert.Null(await _service.EditAsync(Campaign, article.Job.Key, article.Current!, "a", null, "bản cũ", _ct));
        Assert.False(await _service.DecideAsync(Campaign, article.Job.Key, 1, ReviewDecision.Approved, null, _ct));

        _ai.Replies(Bad);
        await ReviewAsync(after);
        Assert.Equal((2, 1), ((await OnlyAsync()).Current!.Number, _ai.Calls.Count));
    }

    [Fact]
    public async Task Returned_article_is_rewritten_with_the_note()
    {
        var article = await SeedAsync();
        await Assert.ThrowsAsync<ArgumentException>(() => _service.DecideAsync(Campaign, article.Job.Key, 1, ReviewDecision.Returned, " ", _ct));
        await _service.DecideAsync(Campaign, article.Job.Key, 1, ReviewDecision.Returned, "Thêm phần bảo quản", _ct);
        _ai.Replies(Fixed);

        WritingEnded? end = null;
        await foreach (var item in _service.ReworkAsync(Campaign, [await OnlyAsync()], Model, WritingSettings.Default, CancellationToken.None, CancellationToken.None))
        {
            end = item as WritingEnded;
        }

        Assert.Equal(WritingEnd.Finished, end!.End);
        Assert.Contains("Thêm phần bảo quản", _ai.Calls[0].User);
        var after = await OnlyAsync();
        Assert.Equal((2, ArticleSource.Reworked, ReviewDecision.Pending, article.Current!.PromptHash), (after.Current!.Number, after.Current.Source, after.Review.Decision, after.Current.PromptHash));
    }

    [Fact]
    public async Task Estimate_gives_a_range_and_sample_is_scored_without_a_campaign()
    {
        var article = await SeedAsync();
        var (least, most) = _service.Estimate([article], Guide, Model, 80);
        Assert.InRange(least.Tokens, 2_500, 5_000);
        Assert.True(most.Tokens > least.Tokens * 2 && most.Usd > least.Usd);

        _ai.Replies(Perfect);
        Assert.Equal(100, (await _service.JudgeSampleAsync("Mình thử rồi nhé", Guide, Model, _ct)).Points);
        Assert.Equal(0, _repository.Spend.Tokens);
        _ai.Replies("hỏng");
        await Assert.ThrowsAsync<AiException>(() => _service.JudgeSampleAsync("a", Guide, Model, _ct));
    }

    private async Task<ArticleRecord> SeedAsync(string brief = "Viết bài", bool social = false)
    {
        var job = new ArticleJob(new ArticleKey(Guid.NewGuid(), 0), 0, "vai trò", brief, social ? null : "đèn ngủ", null, social);
        var owner = Guid.NewGuid();
        await _repository.EnqueueAsync(Campaign, [job], default, _ct);
        await _repository.ClaimAsync(Campaign, job.Key, owner, default, default, _ct);
        await _repository.CompleteAsync(Campaign, job.Key, owner, new WrittenArticle(0, "Đèn ngủ", "mô tả", Original, job.PromptHash, "AI", "m", 1, 1, false, null, null, 1, default), "", _ct);
        return await OnlyAsync();
    }

    private async Task<ArticleRecord> OnlyAsync() => Assert.Single(await _repository.ListAsync(Campaign, _ct));

    private async Task<WritingEnded> ReviewAsync(ArticleRecord article, WritingSettings? settings = null, int threshold = 80, List<WritingEvent>? events = null)
    {
        WritingEvent? last = null;
        await foreach (var item in _service.ReviewAsync(
            Campaign, [article], Guide, Model, settings ?? WritingSettings.Default, new ReviewSettings(null, threshold, false), false, CancellationToken.None, CancellationToken.None))
        {
            events?.Add(item);
            last = item;
        }

        return Assert.IsType<WritingEnded>(last);
    }
}
