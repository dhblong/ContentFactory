using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.ContentGeneration.Tests;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.ContentGeneration.IntegrationTests;

/// <summary>Cả lần chạy trên MariaDB thật, chỉ AI là giả.</summary>
[Collection("MariaDb")]
public sealed class ArticleWritingRunTests(MariaDbFixture fixture) : IClassFixture<MariaDbFixture>
{
    private static readonly AiModelChoice Model = new("AI", AiKind.OpenAI, "k", "m", "", true, 1, 2);

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Guid _campaign = Guid.NewGuid();
    private readonly ScriptedAi _ai = new();

    [Fact]
    public async Task Stopped_run_continues_later_without_losing_or_repeating_articles()
    {
        var service = Service();
        using var stop = new CancellationTokenSource();
        _ai.Before = async (call, ct) =>
        {
            if (call == 25)
            {
                await stop.CancelAsync();
            }

            ct.ThrowIfCancellationRequested();
        };
        var jobs = Jobs(60);

        Assert.Equal(WritingEnd.Paused, (await RunAsync(service, jobs, stop.Token)).End);
        var state = await service.GetAsync(_campaign, _ct);
        var done = state.Articles.Count(a => a.Status == ArticleStatus.Done);
        // 10 luồng cùng chạy: vài lần gọi sau lần 25 có thể đã qua trước khi lệnh dừng tới.
        Assert.InRange(done, 10, 34);
        Assert.Equal(60 - done, state.Articles.Count(a => a.Status == ArticleStatus.Waiting));
        Assert.Equal(done * 1100, state.Spend.Tokens);

        _ai.Before = (_, _) => Task.CompletedTask;
        var rest = state.Articles.Where(a => a.Status == ArticleStatus.Waiting).Select(a => a.Job).ToList();
        Assert.Equal(WritingEnd.Finished, (await RunAsync(service, rest, _ct)).End);
        state = await service.GetAsync(_campaign, _ct);
        Assert.All(state.Articles, a => Assert.Equal((ArticleStatus.Done, 1), (a.Status, a.Current!.Number)));
        Assert.Equal(new WritingSpend(60 * 1100, 60 * 0.0021m, 0), state.Spend);
    }

    [Fact]
    public async Task Article_left_by_a_crashed_app_shows_as_waiting_once_its_lease_ends()
    {
        var repository = fixture.Require().GetRequiredService<IWrittenArticleRepository>();
        var job = Jobs(1);
        var past = DateTime.UtcNow.AddMinutes(-10);
        await repository.EnqueueAsync(_campaign, job, past, _ct);
        Assert.True(await repository.ClaimAsync(_campaign, job[0].Key, Guid.NewGuid(), past, past.AddMinutes(1), _ct));

        Assert.False(await Service().IsBeingWrittenAsync(_campaign, _ct));
        Assert.Equal(ArticleStatus.Waiting, (await Service().GetAsync(_campaign, _ct)).Articles.Single().Status);
        Assert.Equal(WritingEnd.Finished, (await RunAsync(Service(), job, _ct)).End);
        Assert.Equal(ArticleStatus.Done, (await Service().GetAsync(_campaign, _ct)).Articles.Single().Status);
    }

    private ArticleWritingService Service() => new(fixture.Require().GetRequiredService<IWrittenArticleRepository>(), _ai, _ai, TimeProvider.System);

    private static List<ArticleJob> Jobs(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new ArticleJob(new ArticleKey(new Guid(i, 0, 0, new byte[8]), 0), i, "vai trò", $"bài {i}", null, null, false))];

    private async Task<WritingEnded> RunAsync(ArticleWritingService service, List<ArticleJob> jobs, CancellationToken stop)
    {
        WritingEvent? last = null;
        await foreach (var item in service.WriteAsync(_campaign, jobs, Model, new WritingSettings(null, 10, null, null), CancellationToken.None, stop))
        {
            last = item;
        }

        return Assert.IsType<WritingEnded>(last);
    }
}
