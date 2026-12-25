using ContentFactory.ContentGeneration.Application;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.IntegrationTests;

[Collection("MariaDb")]
public sealed class ArticleReviewStorageTests(MariaDbFixture fixture) : IClassFixture<MariaDbFixture>
{
    private static readonly ArticleScore Score = new(
        62, [new StyleFinding(StyleAspect.Address, StyleVerdict.Wrong, [new StyleIssue("Quý khách \"ơi\"", "đổi thành bạn"), new StyleIssue(null, "thiếu câu hỏi")])], ["Giá 200.000đ"],
        new string('a', 64), "Chấm", new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc));

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Guid _campaign = Guid.NewGuid();

    [Fact]
    public async Task Score_decision_and_versions_follow_the_current_version()
    {
        var repository = Repository();
        var key = await SeedAsync(repository);
        Assert.Equal((ReviewDecision.Pending, false, ArticleSource.Written), (await Read(r => r.Review.Decision), await Read(r => r.Review.AutoRevised), await Read(r => r.Current!.Source)));

        Assert.True(await repository.SaveScoreAsync(_campaign, key, 1, Score with { Points = 1 }, _ct));
        Assert.True(await repository.SaveScoreAsync(_campaign, key, 1, Score, _ct));
        Assert.False(await repository.SaveScoreAsync(_campaign, key, 9, Score, _ct));
        Assert.Equivalent(Score, await Read(r => r.Review.Score), strict: true);

        // Bản sửa không tốt hơn: lưu lại nhưng bản đang dùng giữ nguyên.
        Assert.Equal(2, (await Add(1, ArticleSource.Revised, current: false))!.Number);
        Assert.Equal((1, true, 62), (await Read(r => r.Current!.Number), await Read(r => r.Review.AutoRevised), await Read(r => r.Review.Score!.Points)));

        Assert.True(await repository.DecideAsync(_campaign, key, 1, ReviewDecision.Approved, null, _ct));
        Assert.True(await repository.DecideAsync(_campaign, key, 1, ReviewDecision.Approved, null, _ct));
        Assert.Null(await Add(1, ArticleSource.Revised, current: true, undecided: true));
        Assert.Equal(ReviewDecision.Approved, await Read(r => r.Review.Decision));

        // Người dùng sửa bản đã duyệt: thành bản mới, chưa duyệt, chưa có điểm.
        Assert.Equal(3, (await Add(1, ArticleSource.Edited, current: true))!.Number);
        Assert.Equal((3, ReviewDecision.Pending, ArticleSource.Edited), (await Read(r => r.Current!.Number), await Read(r => r.Review.Decision), await Read(r => r.Current!.Source)));
        Assert.Null(await Read(r => r.Review.Score));
        Assert.Null(await Add(1, ArticleSource.Edited, current: true));
        Assert.False(await repository.DecideAsync(_campaign, key, 1, ReviewDecision.Approved, null, _ct));

        Assert.True(await repository.DecideAsync(_campaign, key, 3, ReviewDecision.Returned, "Thêm phần bảo quản", _ct));
        Assert.Equal((ReviewDecision.Returned, "Thêm phần bảo quản"), (await Read(r => r.Review.Decision), await Read(r => r.Review.Note)));
        Assert.Equal([3, 2, 1], (await repository.ListVersionsAsync(_campaign, key, _ct)).Select(v => v.Number));

        await repository.DeleteAsync(_campaign, null, _ct);
        Assert.Empty(await repository.ListAsync(_campaign, _ct));

        Task<WrittenArticle?> Add(int expected, ArticleSource source, bool current, bool undecided = false) =>
            repository.AddVersionAsync(_campaign, key, expected, Article() with { Source = source }, "p", null, current, undecided, _ct);

        async Task<T> Read<T>(Func<ArticleRecord, T> get) => get(Assert.Single(await repository.ListAsync(_campaign, _ct)));
    }

    [Fact]
    public async Task Two_new_versions_at_once_only_one_wins()
    {
        var repository = Repository();
        var key = await SeedAsync(repository);

        var saved = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            repository.AddVersionAsync(_campaign, key, 1, Article() with { Source = ArticleSource.Edited }, "", null, true, false, _ct)));

        Assert.Single(saved, s => s is not null);
    }

    [Fact]
    public async Task Review_and_writing_settings_do_not_overwrite_each_other()
    {
        var repository = Repository();
        Assert.Equal(ReviewSettings.Default, await repository.GetReviewSettingsAsync(_campaign, _ct));
        await repository.SaveReviewSettingsAsync(_campaign, new ReviewSettings("Chấm", 70, true), _ct);
        await repository.SaveSettingsAsync(_campaign, new WritingSettings("Viết", 5, 2.5m, null), _ct);
        await repository.SaveReviewSettingsAsync(_campaign, new ReviewSettings("Chấm", 75, true), _ct);

        Assert.Equal(new ReviewSettings("Chấm", 75, true), await repository.GetReviewSettingsAsync(_campaign, _ct));
        Assert.Equal(new WritingSettings("Viết", 5, 2.5m, null), await repository.GetSettingsAsync(_campaign, _ct));
    }

    private IWrittenArticleRepository Repository() => fixture.Require().GetRequiredService<IWrittenArticleRepository>();

    private static WrittenArticle Article() => new(0, "Tiêu đề", null, "nội dung", new string('b', 64), "AI", "m", 1, 2, false, null, null, 1, new DateTime(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc));

    private async Task<ArticleKey> SeedAsync(IWrittenArticleRepository repository)
    {
        var job = new ArticleJob(new ArticleKey(Guid.NewGuid(), 0), 0, "s", "u", "k", 100, false);
        var (owner, now) = (Guid.NewGuid(), DateTime.UtcNow);
        await repository.EnqueueAsync(_campaign, [job], now, _ct);
        Assert.True(await repository.ClaimAsync(_campaign, job.Key, owner, now, now.AddMinutes(1), _ct));
        await repository.CompleteAsync(_campaign, job.Key, owner, Article(), "p", _ct);
        return job.Key;
    }
}
