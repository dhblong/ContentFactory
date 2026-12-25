using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Application;

namespace ContentFactory.ContentGeneration.Tests;

public sealed class ArticleWritingServiceTests
{
    private static readonly AiModelChoice Model = new("AI", AiKind.OpenAI, "k", "m", "", true, 1, 2);
    private static readonly WritingSettings OneByOne = new(null, 1, null, null);

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;
    private readonly Guid _campaign = Guid.NewGuid();
    private readonly MemoryRepository _repository = new();
    private readonly ScriptedAi _ai = new();
    private readonly JumpingClock _clock = new();
    private readonly CancellationTokenSource _pause = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly ArticleWritingService _service;

    public ArticleWritingServiceTests() => _service = new ArticleWritingService(_repository, _ai, _ai, _clock);

    [Fact]
    public async Task Writes_every_article_in_parallel_and_saves_result_with_cost()
    {
        var both = new TaskCompletionSource();
        _ai.Before = async (call, _) =>
        {
            if (call == 3)
            {
                both.SetResult();
            }

            await both.Task;
        };

        var end = await RunAsync(Jobs(7), OneByOne with { Parallel = 3 });

        Assert.Equal(new WritingEnded(WritingEnd.Finished, null), end);
        Assert.Equal(3, _ai.MostAtOnce);
        var state = await _service.GetAsync(_campaign, _ct);
        Assert.All(state.Articles, a => Assert.Equal(ArticleStatus.Done, a.Status));
        var article = state.Articles[0].Current!;
        Assert.Equal(("Tiêu đề", "mô tả", "Nội dung bài viết", 1, "AI", "m"), (article.Title, article.Meta, article.Body, article.Number, article.AiName, article.Model));
        Assert.Equal(state.Articles[0].Job.PromptHash, article.PromptHash);
        Assert.Equal(new WritingSpend(7 * 1100, 7 * 0.0021m, 0), state.Spend);
        Assert.Equal(new WritingSettings("AI", 3, null, null), state.Settings);
    }

    [Fact]
    public async Task Busy_server_is_retried_with_growing_waits_then_the_article_fails()
    {
        _ai.Script("bài 0", ScriptedAi.Error(AiFailure.Transient), ScriptedAi.Error(AiFailure.Transient));
        _ai.Script("bài 1", [.. Enumerable.Repeat(ScriptedAi.Error(AiFailure.Transient), 4)]);

        var end = await RunAsync(Jobs(3), OneByOne);

        Assert.Equal(WritingEnd.Finished, end.End);
        Assert.Equal([5, 15, 5, 15, 45], _clock.Waits.Select(w => w.TotalSeconds));
        var articles = (await _service.GetAsync(_campaign, _ct)).Articles;
        Assert.Equal([ArticleStatus.Done, ArticleStatus.Failed, ArticleStatus.Done], articles.Select(a => a.Status));
        Assert.Equal(3, articles[0].Current!.Attempts);
        Assert.Equal("lỗi Transient", articles[1].Error);
    }

    [Fact]
    public async Task Rate_limit_uses_the_wait_the_server_asked_for()
    {
        _ai.Script("bài 0", ScriptedAi.Error(AiFailure.RateLimited, TimeSpan.FromSeconds(40)));

        Assert.Equal(WritingEnd.Finished, (await RunAsync(Jobs(1), OneByOne)).End);
        Assert.Equal([TimeSpan.FromSeconds(40)], _clock.Waits);
    }

    [Fact]
    public async Task Very_long_wait_stops_the_run_instead_of_hanging()
    {
        _ai.Script("bài 0", ScriptedAi.Error(AiFailure.RateLimited, TimeSpan.FromHours(5)));

        var end = await RunAsync(Jobs(2), OneByOne);

        Assert.Equal(WritingEnd.Halted, end.End);
        Assert.Contains("300 phút", end.Message);
        Assert.All((await _service.GetAsync(_campaign, _ct)).Articles, a => Assert.Equal(ArticleStatus.Waiting, a.Status));
    }

    [Fact]
    public async Task Bad_key_stops_everything_and_the_article_goes_back_to_waiting()
    {
        _ai.Script("bài 1", ScriptedAi.Error(AiFailure.Configuration));

        var end = await RunAsync(Jobs(4), OneByOne);

        Assert.Equal(new WritingEnded(WritingEnd.Halted, "lỗi Configuration"), end);
        Assert.Equal([ArticleStatus.Done, ArticleStatus.Waiting, ArticleStatus.Waiting, ArticleStatus.Waiting], await StatusesAsync());
        Assert.Equal(2, _ai.Calls.Count);
    }

    [Fact]
    public async Task Refused_and_empty_articles_fail_but_their_tokens_count()
    {
        _ai.Script("bài 0", () => new AiTextReply("Tôi không thể", AiTextStop.Refused, 10, 20));
        _ai.Script("bài 1", () => new AiTextReply("<think>chưa xong", AiTextStop.Complete, 10, 20));

        await RunAsync(Jobs(3), OneByOne);

        var state = await _service.GetAsync(_campaign, _ct);
        Assert.Equal([ArticleStatus.Failed, ArticleStatus.Failed, ArticleStatus.Done], state.Articles.Select(a => a.Status));
        Assert.Contains("từ chối", state.Articles[0].Error);
        Assert.Contains("rỗng", state.Articles[1].Error);
        Assert.Equal(60 + 1100, state.Spend.Tokens);
    }

    [Fact]
    public async Task Truncated_article_gets_one_retry_with_a_larger_limit()
    {
        var cut = new AiTextReply("# T\n\ndở dang", AiTextStop.Truncated, 100, 500);
        _ai.Script("bài 0", () => cut);
        _ai.Script("bài 1", () => cut, () => cut);

        await RunAsync(Jobs(2), OneByOne);

        var articles = (await _service.GetAsync(_campaign, _ct)).Articles;
        Assert.Equal([16_000, 32_000, 16_000, 32_000], _ai.Calls.Select(c => c.MaxOutputTokens));
        Assert.Equal(1500, articles[0].Current!.OutputTokens);
        Assert.Equal(ArticleStatus.Failed, articles[1].Status);
        Assert.Contains("cắt giữa chừng", articles[1].Error);
    }

    [Fact]
    public async Task Five_failures_in_a_row_stop_the_run_but_a_success_resets_the_count()
    {
        foreach (var i in new[] { 0, 1, 2, 3, 5, 6, 7, 8, 9 })
        {
            _ai.Script($"bài {i}", ScriptedAi.Error(AiFailure.Rejected));
        }

        var end = await RunAsync(Jobs(12), OneByOne);

        Assert.Equal(WritingEnd.Halted, end.End);
        Assert.Contains("5 bài liên tiếp", end.Message);
        Assert.Equal(10, _ai.Calls.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public async Task Money_cap_is_never_passed_even_in_parallel(int parallel)
    {
        // Mỗi bài tốn 0,0021 USD; trần đủ cho 4 bài và một phần bài thứ 5.
        var cap = (0.0021m * 4) + 0.001m;
        await RunAsync(Jobs(1, words: 170), OneByOne);

        var end = await RunAsync(Jobs(20, words: 170)[1..], OneByOne with { Parallel = parallel, CapUsd = cap });

        Assert.Equal(WritingEnd.CapReached, end.End);
        var spend = (await _service.GetAsync(_campaign, _ct)).Spend;
        Assert.InRange(spend.Usd, 0.0021m * 4, cap);
        Assert.DoesNotContain(ArticleStatus.Writing, await StatusesAsync());
    }

    [Fact]
    public async Task Token_cap_works_without_prices_and_a_money_cap_needs_prices()
    {
        var unpriced = Model with { InputPrice = null, OutputPrice = null };

        var noPrice = await RunAsync(Jobs(1), OneByOne with { CapUsd = 5 }, unpriced);
        Assert.Equal(WritingEnd.Halted, noPrice.End);
        Assert.Contains("Chưa nhập giá", noPrice.Message);
        Assert.Empty(_ai.Calls);

        var end = await RunAsync(Jobs(9, words: 170), OneByOne with { CapTokens = 3000 }, unpriced);
        Assert.Equal(WritingEnd.CapReached, end.End);
        Assert.Equal(2, _ai.Calls.Count);
        Assert.Equal(new WritingSpend(2200, 0, 2200), (await _service.GetAsync(_campaign, _ct)).Spend);
    }

    [Fact]
    public async Task Pause_finishes_the_current_article_and_takes_no_new_one()
    {
        _ai.Before = async (call, _) =>
        {
            if (call == 2)
            {
                await _pause.CancelAsync();
            }
        };

        Assert.Equal(new WritingEnded(WritingEnd.Paused, null), await RunAsync(Jobs(4), OneByOne));
        Assert.Equal([ArticleStatus.Done, ArticleStatus.Done, ArticleStatus.Waiting, ArticleStatus.Waiting], await StatusesAsync());
    }

    [Fact]
    public async Task Pause_during_the_last_article_still_finishes_the_run()
    {
        _ai.Before = (_, _) => _pause.CancelAsync();

        Assert.Equal(WritingEnd.Finished, (await RunAsync(Jobs(1), OneByOne)).End);
    }

    [Fact]
    public async Task Stop_drops_articles_in_progress_back_to_waiting_and_the_run_can_continue()
    {
        _ai.Before = async (call, ct) =>
        {
            if (call == 3)
            {
                await _stop.CancelAsync();
            }

            if (call >= 2)
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
        };
        var jobs = Jobs(5);

        Assert.Equal(WritingEnd.Paused, (await RunAsync(jobs, OneByOne with { Parallel = 2 })).End);
        Assert.Equal(1, (await StatusesAsync()).Count(s => s == ArticleStatus.Done));
        Assert.Equal(4, (await StatusesAsync()).Count(s => s == ArticleStatus.Waiting));

        _ai.Before = (_, _) => Task.CompletedTask;
        var rest = (await _service.GetAsync(_campaign, _ct)).Articles.Where(a => a.Status == ArticleStatus.Waiting).Select(a => a.Job).ToList();
        Assert.Equal(WritingEnd.Finished, (await RunAsync(rest, OneByOne, stop: _ct)).End);
        Assert.All(await StatusesAsync(), s => Assert.Equal(ArticleStatus.Done, s));
    }

    [Fact]
    public async Task Rewrite_keeps_the_old_version_when_the_new_one_fails_and_adds_one_when_it_works()
    {
        var jobs = Jobs(1);
        await RunAsync(jobs, OneByOne);
        _ai.Script("bài 0", ScriptedAi.Error(AiFailure.Rejected));

        await RunAsync(jobs, OneByOne);
        var failed = (await _service.GetAsync(_campaign, _ct)).Articles.Single();
        Assert.Equal((ArticleStatus.Failed, 1), (failed.Status, failed.Current!.Number));

        await RunAsync(jobs, OneByOne);
        Assert.Equal([2, 1], (await _service.ListVersionsAsync(_campaign, jobs[0].Key, _ct)).Select(v => v.Number));
    }

    [Fact]
    public async Task Two_windows_never_write_the_same_article()
    {
        var jobs = Jobs(12);
        _ai.Before = (_, ct) => Task.Delay(5, ct);

        await Task.WhenAll(RunAsync(jobs, OneByOne with { Parallel = 4 }), RunAsync(jobs, OneByOne with { Parallel = 4 }));

        // Lần chạy sau có thể xếp hàng lại bài đã xong, nhưng không bao giờ viết chung một bài cùng lúc.
        Assert.All(await StatusesAsync(), s => Assert.Equal(ArticleStatus.Done, s));
        Assert.False(await _service.IsBeingWrittenAsync(_campaign, _ct));
    }

    [Fact]
    public async Task Losing_the_database_stops_the_run_with_a_reason()
    {
        _repository.FailOnComplete = true;

        var end = await RunAsync(Jobs(3), OneByOne);

        Assert.Equal(WritingEnd.Halted, end.End);
        Assert.Contains("mất kết nối", end.Message);
        Assert.Single(_ai.Calls);
    }

    [Fact]
    public async Task Article_deleted_while_being_written_is_not_brought_back()
    {
        _ai.Before = (_, _) => _repository.DeleteAsync(_campaign, null, _ct);

        Assert.Equal(WritingEnd.Finished, (await RunAsync(Jobs(1), OneByOne)).End);
        Assert.Empty(await StatusesAsync());
    }

    [Fact]
    public async Task Missing_token_counts_are_estimated_and_marked()
    {
        _ai.Script("bài 0", () => ScriptedAi.Good with { InputTokens = null, OutputTokens = null });

        await RunAsync(Jobs(1), OneByOne);

        var current = (await _service.GetAsync(_campaign, _ct)).Articles.Single().Current!;
        Assert.True(current.TokensEstimated);
        Assert.InRange(current.OutputTokens, 10, 100);
    }

    [Fact]
    public async Task Estimate_learns_from_written_articles()
    {
        var jobs = Jobs(10, words: 1000);
        var before = _service.Estimate(await _service.GetAsync(_campaign, _ct), jobs, Model);
        Assert.InRange(before.Tokens, 60_000, 61_000);
        Assert.Null(_service.Estimate(await _service.GetAsync(_campaign, _ct), jobs, Model with { InputPrice = null }).Usd);

        await RunAsync(jobs[..2], OneByOne);

        var after = _service.Estimate(await _service.GetAsync(_campaign, _ct), jobs, Model);
        Assert.InRange(after.Tokens, 10_000, 11_000);
        Assert.InRange(after.Usd!.Value, 0.02m, 0.021m);
    }

    private static List<ArticleJob> Jobs(int count, int? words = null) =>
        [.. Enumerable.Range(0, count).Select(i => new ArticleJob(new ArticleKey(new Guid(i, 0, 0, new byte[8]), 0), i, "vai trò", $"bài {i}", null, words, false))];

    private async Task<List<ArticleStatus>> StatusesAsync() => [.. (await _service.GetAsync(_campaign, _ct)).Articles.Select(a => a.Status)];

    private async Task<WritingEnded> RunAsync(List<ArticleJob> jobs, WritingSettings settings, AiModelChoice? model = null, CancellationToken? stop = null)
    {
        WritingEvent? last = null;
        await foreach (var item in _service.WriteAsync(_campaign, jobs, model ?? Model, settings, _pause.Token, stop ?? _stop.Token))
        {
            Assert.IsNotType<WritingEnded>(last);
            last = item;
        }

        return Assert.IsType<WritingEnded>(last);
    }
}
