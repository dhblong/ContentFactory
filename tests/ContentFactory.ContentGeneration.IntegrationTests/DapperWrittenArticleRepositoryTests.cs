using ContentFactory.ContentGeneration.Application;
using ContentFactory.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.IntegrationTests;

[Collection("MariaDb")]
public sealed class DapperWrittenArticleRepositoryTests(MariaDbFixture fixture) : IClassFixture<MariaDbFixture>
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Guid _campaign = Guid.NewGuid();
    private readonly Guid _me = Guid.NewGuid();

    private IWrittenArticleRepository Repository => fixture.Require().GetRequiredService<IWrittenArticleRepository>();

    [Fact]
    public async Task Article_round_trips_and_a_rewrite_adds_a_version()
    {
        var job = Job(0) with { MainKeyword = "đèn \"ngủ\" 🌙", WordCount = 1500, Social = true };
        await Repository.EnqueueAsync(_campaign, [job, Job(1)], Now, _ct);
        Assert.Equal([job, Job(1)], (await Repository.ListAsync(_campaign, _ct)).Select(a => a.Job), JobComparer);

        var article = Article(job) with { InputPrice = 0.25m, OutputPrice = 12.5m, TokensEstimated = true };
        var first = await WriteAsync(job, article);
        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);
        var waiting = (await Repository.ListAsync(_campaign, _ct))[0];
        Assert.Equal((ArticleStatus.Waiting, article with { Number = 1 }), (waiting.Status, waiting.Current));

        var second = await WriteAsync(job, article with { Title = null, Meta = null, InputPrice = null, OutputPrice = null });
        Assert.Equal((1, 2), (first!.Number, second!.Number));
        Assert.Equal([second, first], await Repository.ListVersionsAsync(_campaign, job.Key, _ct));
        var done = (await Repository.ListAsync(_campaign, _ct))[0];
        Assert.Equal((ArticleStatus.Done, second), (done.Status, done.Current));
    }

    [Fact]
    public async Task Only_one_of_many_windows_gets_an_article()
    {
        var job = Job(0);
        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);

        var claims = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Repository.ClaimAsync(_campaign, job.Key, Guid.NewGuid(), Now, Now.AddMinutes(1), _ct)));

        Assert.Single(claims, c => c);
    }

    [Fact]
    public async Task Article_of_a_closed_app_can_be_taken_again_but_a_live_one_cannot()
    {
        var job = Job(0);
        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);
        Assert.True(await Repository.ClaimAsync(_campaign, job.Key, _me, Now, Now.AddMinutes(1), _ct));

        Assert.True(await Repository.HasLiveWriterAsync(_campaign, Now, _ct));
        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);
        Assert.False(await Repository.ClaimAsync(_campaign, job.Key, Guid.NewGuid(), Now, Now.AddMinutes(1), _ct));

        await Repository.RenewAsync(_me, Now.AddMinutes(5), _ct);
        Assert.True(await Repository.HasLiveWriterAsync(_campaign, Now.AddMinutes(4), _ct));

        var later = Now.AddMinutes(6);
        Assert.False(await Repository.HasLiveWriterAsync(_campaign, later, _ct));
        Assert.True(await Repository.ClaimAsync(_campaign, job.Key, Guid.NewGuid(), later, later.AddMinutes(1), _ct));
        Assert.Null(await Repository.CompleteAsync(_campaign, job.Key, _me, Article(job), "p", _ct));
    }

    [Fact]
    public async Task Release_and_fail_only_work_for_the_owner()
    {
        var job = Job(0);
        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);
        await Repository.ClaimAsync(_campaign, job.Key, _me, Now, Now.AddMinutes(1), _ct);

        await Repository.FailAsync(_campaign, job.Key, Guid.NewGuid(), "người khác", _ct);
        Assert.Equal(ArticleStatus.Writing, (await Repository.ListAsync(_campaign, _ct))[0].Status);
        await Repository.FailAsync(_campaign, job.Key, _me, "bị từ chối", _ct);
        var failed = (await Repository.ListAsync(_campaign, _ct))[0];
        Assert.Equal((ArticleStatus.Failed, "bị từ chối"), (failed.Status, failed.Error));

        await Repository.EnqueueAsync(_campaign, [job], Now, _ct);
        await Repository.ClaimAsync(_campaign, job.Key, _me, Now, Now.AddMinutes(1), _ct);
        await Repository.ReleaseAsync(_campaign, job.Key, _me, _ct);
        Assert.Equal(ArticleStatus.Waiting, (await Repository.ListAsync(_campaign, _ct))[0].Status);
    }

    [Fact]
    public async Task Spend_and_settings_round_trip_and_deleting_one_article_keeps_the_spend()
    {
        Assert.Equal(WritingSpend.None, await Repository.GetSpendAsync(_campaign, _ct));
        Assert.Equal(WritingSettings.Default, await Repository.GetSettingsAsync(_campaign, _ct));
        await Repository.AddUsageAsync(_campaign, "AI", "m", 100, 1000, false, 0.00123456m, Now, _ct);
        await Repository.AddUsageAsync(_campaign, "AI", "m", 5, 6, true, null, Now, _ct);
        var settings = new WritingSettings("AI", 7, 12.5m, 9_000_000_000);
        await Repository.SaveSettingsAsync(_campaign, WritingSettings.Default, _ct);
        await Repository.SaveSettingsAsync(_campaign, settings, _ct);
        await Repository.EnqueueAsync(_campaign, [Job(0), Job(1), Job(2)], Now, _ct);
        await WriteAsync(Job(0), Article(Job(0)));
        await WriteAsync(Job(1), Article(Job(1)));

        Assert.Equal(settings, await Repository.GetSettingsAsync(_campaign, _ct));
        Assert.Equal((2, 1), (await Repository.CountWrittenAsync(_campaign, null, _ct), await Repository.CountWrittenAsync(_campaign, Job(0).Key.TopicId, _ct)));

        await Repository.DeleteAsync(_campaign, Job(0).Key.TopicId, _ct);
        Assert.Equal([1, 2], (await Repository.ListAsync(_campaign, _ct)).Select(a => a.Job.Position));
        Assert.Equal(new WritingSpend(1111, 0.00123456m, 11), await Repository.GetSpendAsync(_campaign, _ct));

        await Repository.DeleteAsync(_campaign, null, _ct);
        Assert.Empty(await Repository.ListAsync(_campaign, _ct));
        Assert.Empty(await Repository.ListVersionsAsync(_campaign, Job(1).Key, _ct));
        Assert.Equal(WritingSpend.None, await Repository.GetSpendAsync(_campaign, _ct));
    }

    [Fact]
    public void Migration_can_run_twice() => Assert.True(fixture.Require().GetRequiredService<IDatabaseMigrator>().Migrate().IsSuccess);

    private static readonly IEqualityComparer<ArticleJob> JobComparer = EqualityComparer<ArticleJob>.Default;

    private async Task<WrittenArticle?> WriteAsync(ArticleJob job, WrittenArticle article)
    {
        Assert.True(await Repository.ClaimAsync(_campaign, job.Key, _me, Now, Now.AddMinutes(1), _ct));
        return await Repository.CompleteAsync(_campaign, job.Key, _me, article, "prompt đầy đủ", _ct);
    }

    private static ArticleJob Job(int i) => new(new ArticleKey(new Guid(i, 0, 0, new byte[8]), i % 2), i, "vai trò", $"viết bài {i}", null, null, false);

    private static WrittenArticle Article(ArticleJob job) =>
        new(0, "Đèn ngủ 🌙", "Mô tả", "## Mục\n\nNội dung", job.PromptHash, "AI", "m", 100, 1000, false, 1, 2, 1, Now);
}
