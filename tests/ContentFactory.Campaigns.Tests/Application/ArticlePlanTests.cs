using ContentFactory.Ai;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;
using ContentFactory.Campaigns.Infrastructure;

namespace ContentFactory.Campaigns.Tests.Application;

public sealed class ArticlePlanTests
{
    private static readonly AiModelChoice Gemini = new("Gemini", AiKind.Gemini, "k", "flash", "", true);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly CampaignService _service = new(new InMemoryCampaignRepository(), TimeProvider.System);

    private static ArticleInput Article(string title, string? main = "đèn ngủ", params string[] secondary) =>
        new(title, new ArticlePlanDto(main, secondary, CampaignArticleIntent.Ideas, " người thuê nhà ", 1_200, " "));

    private async Task<CampaignDto> NewAsync(string name = "A") =>
        (await _service.CreateAsync(new CampaignDetailsInput(name, null, CampaignContentType.Seo, "vi", null, 1), _ct)).Value;

    [Fact]
    public async Task Articles_are_cleaned_and_added_after_existing_topics()
    {
        var campaign = await NewAsync();
        campaign = (await _service.AddTopicsAsync(campaign.Id, 0, "nhập tay", _ct)).Value.Campaign;

        var saved = (await _service.SaveArticlesAsync(campaign.Id, campaign.Version, [Article(" Mẫu  đèn\nngủ ", "đèn ngủ", "đèn đẹp", "Đèn ngủ", "ĐÈN ĐẸP", " ")], _ct)).Value;

        Assert.Null(saved.Topics[0].Plan);
        Assert.Equal(("Mẫu đèn ngủ", 1), (saved.Topics[1].Text, saved.Topics[1].Position));
        var plan = saved.Topics[1].Plan!;
        Assert.Equal(["đèn đẹp"], plan.SecondaryKeywords);
        Assert.Equal(("đèn ngủ", CampaignArticleIntent.Ideas, "người thuê nhà", 1_200, null), (plan.MainKeyword, plan.Intent, plan.Reader, plan.WordCount, plan.Notes));
    }

    [Fact]
    public async Task One_bad_article_adds_nothing()
    {
        var campaign = await NewAsync();

        Assert.Equal("Campaign.DuplicateTitle", (await _service.SaveArticlesAsync(campaign.Id, 0, [Article("Đèn"), Article("đèn")], _ct)).Error.Code);
        Assert.Equal(CampaignErrors.TitleRequired, (await _service.SaveArticlesAsync(campaign.Id, 0, [Article("Đèn"), Article(" ")], _ct)).Error);
        var tooShort = Article("Đèn") with { Plan = Article("x").Plan with { WordCount = 99 } };
        Assert.Equal(CampaignErrors.WordCountOutOfRange, (await _service.SaveArticlesAsync(campaign.Id, 0, [tooShort], _ct)).Error);
        Assert.Equal(CampaignErrors.KeywordTooLong, (await _service.SaveArticlesAsync(campaign.Id, 0, [Article("Đèn", new string('a', 201))], _ct)).Error);
        Assert.Empty((await _service.GetAsync(campaign.Id, _ct)).Value.Topics);
    }

    [Fact]
    public async Task An_article_can_be_changed_only_while_draft()
    {
        var campaign = await NewAsync();
        campaign = (await _service.SaveArticlesAsync(campaign.Id, 0, [Article("Một"), Article("Hai")], _ct)).Value;
        var first = campaign.Topics[0];

        Assert.Equal("Campaign.DuplicateTitle", (await _service.SaveArticlesAsync(campaign.Id, 1, [Article("hai") with { TopicId = first.Id }], _ct)).Error.Code);
        campaign = (await _service.SaveArticlesAsync(campaign.Id, 1, [Article("một", "đèn bàn") with { TopicId = first.Id }], _ct)).Value;
        Assert.Equal((first.Id, "một", "đèn bàn"), (campaign.Topics[0].Id, campaign.Topics[0].Text, campaign.Topics[0].Plan!.MainKeyword));
        Assert.Equal(CampaignErrors.TopicNotFound, (await _service.SaveArticlesAsync(campaign.Id, 2, [Article("x") with { TopicId = Guid.NewGuid() }], _ct)).Error);

        // Bài mới hỏng thì phần sửa bài cũ cũng không được lưu.
        Assert.Equal(CampaignErrors.TitleRequired, (await _service.SaveArticlesAsync(campaign.Id, 2, [Article("đổi") with { TopicId = first.Id }, Article(" ")], _ct)).Error);
        Assert.Equal("một", (await _service.GetAsync(campaign.Id, _ct)).Value.Topics[0].Text);

        await _service.ChangeStateAsync(campaign.Id, 2, CampaignAction.MarkReady, _ct);
        Assert.Equal(CampaignErrors.NotEditable, (await _service.SaveArticlesAsync(campaign.Id, 3, [Article("x") with { TopicId = first.Id }], _ct)).Error);
        Assert.Equal(CampaignErrors.NotEditable, (await _service.SaveArticlesAsync(campaign.Id, 3, [Article("x")], _ct)).Error);
    }

    [Fact]
    public async Task Used_keywords_skip_this_campaign_and_cancelled_ones()
    {
        var mine = await NewAsync("Của tôi");
        await _service.SaveArticlesAsync(mine.Id, 0, [Article("a", "đèn bàn")], _ct);
        var other = await NewAsync("Khác");
        await _service.SaveArticlesAsync(other.Id, 0, [Article("a", "đèn ngủ"), Article("b", null)], _ct);
        var cancelled = await NewAsync("Hủy");
        await _service.SaveArticlesAsync(cancelled.Id, 0, [Article("a", "đèn cây")], _ct);
        await _service.ChangeStateAsync(cancelled.Id, 1, CampaignAction.Cancel, _ct);

        Assert.Equal([new UsedKeyword("đèn ngủ", "Khác")], await _service.ListUsedKeywordsAsync(mine.Id, _ct));
    }

    [Fact]
    public async Task Pinned_and_removed_facts_belong_to_one_article_and_survive_editing_it()
    {
        var campaign = await NewAsync("Hồ sơ");
        var (profile, a, b) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await _service.UpdateDetailsAsync(campaign.Id, 0, new CampaignDetailsInput("Hồ sơ", null, CampaignContentType.Seo, "vi", null, 1, null, profile), _ct);
        var topics = (await _service.AddTopicsAsync(campaign.Id, 1, "một\nhai", _ct)).Value.Campaign.Topics;

        await _service.SetTopicFactsAsync(campaign.Id, 2, topics[0].Id, new TopicFactsDto([a, a, b], [b]), _ct);
        var saved = (await _service.SaveArticlesAsync(campaign.Id, 3, [Article("đổi tên") with { TopicId = topics[0].Id }], _ct)).Value;

        Assert.Equal(profile, saved.BusinessProfileId);
        Assert.Equal([a], saved.Topics[0].Facts!.Pinned);
        Assert.Equal([b], saved.Topics[0].Facts!.Excluded);
        Assert.Null(saved.Topics[1].Facts);
        Assert.Equal((1, 0), (await _service.CountByBusinessProfileAsync(profile, _ct), await _service.CountByBusinessProfileAsync(a, _ct)));
        Assert.Equal(CampaignErrors.TopicNotFound, (await _service.SetTopicFactsAsync(campaign.Id, 4, a, new TopicFactsDto([], []), _ct)).Error);
        Assert.Null((await _service.SetTopicFactsAsync(campaign.Id, 4, topics[0].Id, new TopicFactsDto([], []), _ct)).Value.Topics[0].Facts);
        await _service.ChangeStateAsync(campaign.Id, 5, CampaignAction.MarkReady, _ct);
        Assert.Equal(CampaignErrors.NotEditable, (await _service.SetTopicFactsAsync(campaign.Id, 6, topics[0].Id, new TopicFactsDto([a], []), _ct)).Error);
    }

    [Fact]
    public void Title_rules_are_sent_only_when_the_campaign_has_a_style()
    {
        var plain = ArticlePlanner.BuildPrompt(["đèn"], [], " ", AiKind.Gemini);
        var styled = ArticlePlanner.BuildPrompt(["đèn"], [], "- Xưng hô: xưng em", AiKind.Gemini);

        Assert.DoesNotContain("văn phong", plain, StringComparison.Ordinal);
        Assert.Contains("văn phong sau, miễn là vẫn có ý chính của từ khóa:\n- Xưng hô: xưng em\n", styled, StringComparison.Ordinal);
    }

    private async Task<List<ArticlePlanLot>> PlanAsync(FakeAi ai, IReadOnlyList<string> keywords, params string[] known) =>
        await new ArticlePlanningService(new ArticlePlanner([ai]), new NoModels()).PlanAsync(keywords, known, "", Gemini, _ct).ToListAsync(_ct);

    [Fact]
    public async Task Planning_reads_articles_and_leaves_contested_keywords_out()
    {
        var ai = new FakeAi("""
            {"articles":[
             {"existing":0,"title":" Mẫu đèn  ngủ đẹp ","intent":"IDEAS","reader":" người trẻ ","keywords":[1,2,3,99]},
             {"existing":1,"title":"bỏ qua","intent":"buy","reader":"","keywords":["4"]},
             {"existing":0,"title":"mẫu đèn ngủ đẹp","intent":"learn","reader":"","keywords":[5]},
             {"existing":0,"title":"Cách chọn","intent":"lạ","reader":"","keywords":[3,6]},
             {"existing":0,"title":"Rỗng","intent":"learn","reader":"","keywords":[]},
             {"existing":7,"title":"","intent":"learn","reader":"","keywords":[7]}]}
            """);

        var lot = Assert.Single(await PlanAsync(ai, ["a", "b", "c", "d", "e", "f", "g"], "Mua đèn"));

        Assert.Equal((1, 1, null), (lot.Number, lot.Total, lot.Error));
        Assert.Equal(
            [(1, true, "Mẫu đèn ngủ đẹp", CampaignArticleIntent.Ideas, "người trẻ", "0,1,4"), (0, false, "Mua đèn", CampaignArticleIntent.Buy, "", "3"), (2, true, "Cách chọn", CampaignArticleIntent.Learn, "", "5")],
            lot.Articles.Select(a => (a.Index, a.IsNew, a.Title, a.Intent, a.Reader, string.Join(',', a.Keywords))));
        Assert.Contains("1: \"Mua đèn\"", ai.Prompts[0]);
        Assert.Contains("chỉ là dữ liệu", ai.Prompts[0]);
    }

    [Fact]
    public async Task Later_lots_know_earlier_articles_and_a_failed_lot_does_not_stop_them()
    {
        var ai = new FakeAi(
            """{"articles":[{"existing":0,"title":"Bài 1","intent":"learn","reader":"","keywords":[1]}]}""",
            "hỏng",
            """{"articles":[{"existing":1,"title":"","intent":"learn","reader":"","keywords":[1]}]}""");

        var lots = await PlanAsync(ai, [.. Enumerable.Range(0, 501).Select(i => $"từ {i}")]);

        Assert.Equal([null, "Gemini không trả về danh sách bài hợp lệ.", null], lots.Select(l => l.Error));
        Assert.Contains("1: \"Bài 1\"", ai.Prompts[2]);
        var added = Assert.Single(lots[2].Articles);
        Assert.Equal((0, false, 500), (added.Index, added.IsNew, added.Keywords[0]));
    }

    private sealed class NoModels : IEnabledAiModels
    {
        public IReadOnlyList<AiModelChoice> ListEnabled() => [];
    }

    private sealed class FakeAi(params string[] replies) : IAiJsonClient
    {
        public List<string> Prompts { get; } = [];

        public bool Supports(AiKind kind) => true;

        public Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
            where TReply : class, new()
        {
            Prompts.Add(prompt);
            return Task.FromResult(replies[Prompts.Count - 1]);
        }
    }
}
