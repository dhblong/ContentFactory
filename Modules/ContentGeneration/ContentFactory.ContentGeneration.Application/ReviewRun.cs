using System.Threading.Channels;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Domain;

namespace ContentFactory.ContentGeneration.Application;

/// <summary>
/// Chấm, sửa một lần rồi chấm lại. Không giữ chỗ bài như khi viết: mỗi lần lưu kiểm tra bản đang dùng còn đúng là bản đã đọc,
/// nên không bao giờ đè lên bản mới hơn hoặc bản người dùng vừa quyết định.
/// </summary>
internal sealed class ReviewRun(
    IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock, Guid campaignId, IReadOnlyList<ArticleRecord> articles, ReviewGuide guide,
    AiModelChoice model, WritingSettings settings, ReviewSettings review, bool again, ChannelWriter<WritingEvent> events, CancellationToken pause, CancellationToken stop)
    : AiRun<ArticleRecord>(repository, ai, clock, campaignId, articles, settings, events, pause, stop)
{
    private const int MinWordsKeptPercent = 70;

    protected override Task PrepareAsync() => Repository.SaveReviewSettingsAsync(CampaignId, review with { AiName = model.Name }, CancellationToken.None);

    protected override async Task ProcessAsync(ArticleRecord article)
    {
        var current = article.Current!;
        var score = again ? null : article.Review.Score;
        if (score is null)
        {
            Progress(article, "Đang chấm…");
            var judged = await JudgeAsync(article, current);
            if (judged.Score is null)
            {
                End(article, judged.Error);
                return;
            }

            score = judged.Score;
            if (!await Repository.SaveScoreAsync(CampaignId, article.Job.Key, current.Number, score, CancellationToken.None))
            {
                // Bài đã bị xóa trong lúc chấm.
                Progress(article, null);
                return;
            }

            article = article with { Review = article.Review with { Score = score } };
            Changed(article);
        }

        if (ArticleReviewService.CanAutoRevise(article, review.Threshold))
        {
            await ReviseAsync(article, current, score);
        }
        else
        {
            End(article, null, done: true);
        }
    }

    private async Task ReviseAsync(ArticleRecord article, WrittenArticle current, ArticleScore score)
    {
        Progress(article, "Đang sửa…");
        var request = StyleJudge.RevisePrompt(guide, current, score, article.Job.Social);
        // Tính cả lần chấm lại, để không sửa xong rồi hết mức trần mà chưa biết bản sửa có tốt hơn không.
        var outcome = await CallAsync(model, request, () => ReviewCost.Sum(ReviewCost.Revise(request, current, model), ReviewCost.Judge(StyleJudge.JudgePrompt(guide, current.Markdown, article.Job.User, article.Job.Social), model)));
        if (outcome.Reply is not { } reply)
        {
            End(article, outcome.Error);
            return;
        }

        var text = ArticleText.Parse(reply.Text, article.Job.Social);
        if (reply.Stop != AiTextStop.Complete || text.WordCount == 0)
        {
            End(article, $"{model.Name} không trả về bản sửa đầy đủ.");
            return;
        }

        var revised = ReviewRunText.Version(text, current.PromptHash, model, outcome, ArticleSource.Revised, Now);
        Progress(article, "Đang chấm lại…");
        var judged = await JudgeAsync(article, revised);
        var better = judged.Score is { } points && points.Points > score.Points && KeepsEssentials(article.Job, current, text);
        // Bản sửa không được dùng vẫn lưu lại: tiền đã trả, và để không sửa lần nữa.
        var saved = await Repository.AddVersionAsync(
            CampaignId, article.Job.Key, current.Number, revised, $"{request.System}\n\n{request.User}", judged.Score, makeCurrent: better, onlyUndecided: true, CancellationToken.None);
        if (saved is not null)
        {
            Changed(better
                ? article with { Current = saved, Review = new ArticleReview(ReviewDecision.Pending, null, judged.Score, true) }
                : article with { Review = article.Review with { AutoRevised = true } });
        }

        End(article, judged.Score is null ? judged.Error ?? "Bản sửa chưa được chấm lại nên chưa dùng; xem ở danh sách phiên bản." : null, done: true);
    }

    private async Task<(ArticleScore? Score, string? Error)> JudgeAsync(ArticleRecord article, WrittenArticle version)
    {
        var request = StyleJudge.JudgePrompt(guide, version.Markdown, article.Job.User, article.Job.Social);
        // Trả lời không đọc được thì hỏi lại đúng một lần.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var outcome = await CallAsync(model, request, () => ReviewCost.Judge(request, model));
            if (outcome.Reply is not { } reply)
            {
                return (null, outcome.Error);
            }

            if (reply.Stop == AiTextStop.Refused)
            {
                return (null, $"{model.Name} từ chối chấm bài này.");
            }

            if (StyleJudge.Read(reply.Text, guide, version.Markdown, article.Job.User, article.Job.Social, model.Name, Now) is { } score)
            {
                return (score, null);
            }
        }

        return (null, $"{model.Name} trả lời không đúng dạng yêu cầu.");
    }

    private static bool KeepsEssentials(ArticleJob job, WrittenArticle before, ArticleText after)
    {
        var old = new ArticleText(before.Title, before.Meta, before.Body);
        return (string.IsNullOrWhiteSpace(job.MainKeyword) || !ArticleChecks.Mentions(old, job.MainKeyword) || ArticleChecks.Mentions(after, job.MainKeyword))
            && ArticleChecks.CountToVerify(after) >= ArticleChecks.CountToVerify(old)
            && after.WordCount * 100 >= old.WordCount * MinWordsKeptPercent
            && (old.Title is null || after.Title is not null)
            && (old.Meta is null || after.Meta is not null);
    }

    /// <param name="done">False và không có lỗi nghĩa là bỏ dở vì tạm dừng: bài trở lại hàng đợi.</param>
    private void End(ArticleRecord article, string? error, bool done = false)
    {
        Progress(article, null, error);
        if (error is not null)
        {
            Failed(error);
        }
        else if (done)
        {
            Succeeded();
        }
        else
        {
            Requeue(article);
        }
    }

    private void Changed(ArticleRecord article)
    {
        lock (Gate)
        {
            Events.TryWrite(new ArticleChanged(article, Spend));
        }
    }

    private void Progress(ArticleRecord article, string? activity, string? error = null)
    {
        lock (Gate)
        {
            Events.TryWrite(new ReviewProgress(article.Job.Key, activity, error, Spend));
        }
    }
}

/// <summary>Viết lại các bài người dùng trả về, theo ghi chú.</summary>
internal sealed class ReworkRun(
    IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock, Guid campaignId, IReadOnlyList<ArticleRecord> articles,
    AiModelChoice model, WritingSettings settings, ChannelWriter<WritingEvent> events, CancellationToken pause, CancellationToken stop)
    : AiRun<ArticleRecord>(repository, ai, clock, campaignId, articles, settings, events, pause, stop)
{
    protected override Task PrepareAsync() => Task.CompletedTask;

    protected override async Task ProcessAsync(ArticleRecord article)
    {
        var current = article.Current!;
        Report("Đang viết lại…");
        var request = StyleJudge.ReworkPrompt(article.Job, current, article.Review.Note!);
        var outcome = await CallAsync(model, request, () => ReviewCost.Revise(request, current, model));
        if (outcome.Reply is not { } reply)
        {
            Report(null, outcome.Error);
            if (outcome.Error is null)
            {
                Requeue(article);
            }
            else
            {
                Failed(outcome.Error);
            }

            return;
        }

        var text = ArticleText.Parse(reply.Text, article.Job.Social);
        if (reply.Stop != AiTextStop.Complete || text.WordCount == 0)
        {
            var error = $"{model.Name} không trả về bài đầy đủ.";
            Report(null, error);
            Failed(error);
            return;
        }

        var saved = await Repository.AddVersionAsync(
            CampaignId, article.Job.Key, current.Number, ReviewRunText.Version(text, current.PromptHash, model, outcome, ArticleSource.Reworked, Now),
            $"{request.System}\n\n{request.User}", null, makeCurrent: true, onlyUndecided: false, CancellationToken.None);
        Succeeded();
        if (saved is not null)
        {
            lock (Gate)
            {
                Events.TryWrite(new ArticleChanged(article with { Current = saved, Review = ArticleReview.None }, Spend));
            }
        }

        Report(null, saved is null ? "Bài đã có bản mới hơn nên không dùng bản viết lại." : null);

        void Report(string? activity, string? error = null)
        {
            lock (Gate)
            {
                Events.TryWrite(new ReviewProgress(article.Job.Key, activity, error, Spend));
            }
        }
    }
}

internal static class ReviewRunText
{
    public static WrittenArticle Version(ArticleText text, string promptHash, AiModelChoice model, AiOutcome outcome, ArticleSource source, DateTime now) => new(
        0, text.Title, text.Meta, text.Body, promptHash, model.Name, model.Model, outcome.Input, outcome.Output, outcome.Estimated, model.InputPrice, model.OutputPrice, outcome.Calls, now)
    {
        Source = source,
    };
}

/// <summary>Ước tính thận trọng cho lần chấm và lần sửa.</summary>
internal static class ReviewCost
{
    private const long JudgeOutput = 2_500;

    public static (long Tokens, decimal? Usd) Judge(AiTextRequest request, AiModelChoice model) => Cost(request, JudgeOutput, model);

    public static (long Tokens, decimal? Usd) Revise(AiTextRequest request, WrittenArticle article, AiModelChoice model) =>
        Cost(request, (long)(CostEstimator.TokensIn(article.Markdown) * 1.3), model);

    public static (long Tokens, decimal? Usd) Sum((long Tokens, decimal? Usd) a, (long Tokens, decimal? Usd) b) => (a.Tokens + b.Tokens, a.Usd + b.Usd);

    private static (long Tokens, decimal? Usd) Cost(AiTextRequest request, long output, AiModelChoice model)
    {
        var input = CostEstimator.TokensIn(request.System) + CostEstimator.TokensIn(request.User);
        return (input + output, CostEstimator.Price(model, input, output));
    }
}
