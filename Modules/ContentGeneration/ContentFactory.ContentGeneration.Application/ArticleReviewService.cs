using System.Threading.Channels;
using ContentFactory.Ai;

namespace ContentFactory.ContentGeneration.Application;

public sealed class ArticleReviewService(IWrittenArticleRepository repository, IAiTextClient ai, TimeProvider clock) : IArticleReviewService
{
    public bool NeedsReview(ArticleRecord article, int threshold)
    {
        ArgumentNullException.ThrowIfNull(article);
        return article is { Status: ArticleStatus.Done or ArticleStatus.Failed, Current: not null, Review.Decision: ReviewDecision.Pending }
            && (article.Review.Score is null || CanAutoRevise(article, threshold));
    }

    /// <summary>Chỉ sửa bản AI viết lần đầu: không tự sửa đè lên bản người dùng đã sửa hoặc đã góp ý.</summary>
    internal static bool CanAutoRevise(ArticleRecord article, int threshold) =>
        article is { Current.Source: ArticleSource.Written, Review: { Decision: ReviewDecision.Pending, AutoRevised: false, Score: { } score } } && score.Points < threshold;

    public (WritingEstimate Least, WritingEstimate Most) Estimate(IReadOnlyList<ArticleRecord> articles, ReviewGuide guide, AiModelChoice model, int threshold)
    {
        ArgumentNullException.ThrowIfNull(articles);
        ArgumentNullException.ThrowIfNull(guide);
        ArgumentNullException.ThrowIfNull(model);
        (long Tokens, decimal? Usd) zero = (0, model.HasPrice ? 0 : null);
        var (least, most) = (zero, zero);
        foreach (var article in articles)
        {
            var current = article.Current!;
            var judge = ReviewCost.Judge(StyleJudge.JudgePrompt(guide, current.Markdown, article.Job.User, article.Job.Social), model);
            var score = article.Review.Score ?? new ArticleScore(0, [], [], "", "", default);
            var revise = ReviewCost.Sum(ReviewCost.Revise(StyleJudge.RevisePrompt(guide, current, score, article.Job.Social), current, model), judge);
            var mustRevise = article.Review.Score is not null && CanAutoRevise(article, threshold);
            var mayRevise = threshold > 0 && current.Source == ArticleSource.Written && !article.Review.AutoRevised;
            least = ReviewCost.Sum(least, mustRevise ? revise : judge);
            most = ReviewCost.Sum(most, mustRevise ? revise : mayRevise ? ReviewCost.Sum(judge, revise) : judge);
        }

        return (new WritingEstimate(least.Tokens, least.Usd), new WritingEstimate(most.Tokens, most.Usd));
    }

    public IAsyncEnumerable<WritingEvent> ReviewAsync(
        Guid campaignId, IReadOnlyList<ArticleRecord> articles, ReviewGuide guide, AiModelChoice model, WritingSettings settings, ReviewSettings review, bool again,
        CancellationToken pause, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(guide);
        return RunAsync(model, settings, events => new ReviewRun(repository, ai, clock, campaignId, articles, guide, model, settings, review, again, events, pause, stop).ExecuteAsync());
    }

    public IAsyncEnumerable<WritingEvent> ReworkAsync(
        Guid campaignId, IReadOnlyList<ArticleRecord> articles, AiModelChoice model, WritingSettings settings, CancellationToken pause, CancellationToken stop) =>
        RunAsync(model, settings, events => new ReworkRun(repository, ai, clock, campaignId, articles, model, settings, events, pause, stop).ExecuteAsync());

    /// <summary>Chạy nền để giao diện không phải chờ cơ sở dữ liệu và AI; đọc sự kiện tới khi lần chạy kết thúc hẳn.</summary>
    internal static async IAsyncEnumerable<WritingEvent> RunAsync(AiModelChoice model, WritingSettings settings, Func<ChannelWriter<WritingEvent>, Task> run)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.CapUsd is not null && !model.HasPrice)
        {
            yield return new WritingEnded(WritingEnd.Halted, $"Chưa nhập giá token của {model.Name} nên không tính được mức trần bằng tiền. Vào Cài đặt → AI để nhập.");
            yield break;
        }

        var events = Channel.CreateUnbounded<WritingEvent>();
        var work = Task.Run(() => run(events.Writer), CancellationToken.None);
        // Không truyền token: bài đang dở phải được trả lại trước khi kết thúc.
        await foreach (var item in events.Reader.ReadAllAsync(CancellationToken.None))
        {
            yield return item;
        }

        await work;
    }

    public Task<bool> DecideAsync(Guid campaignId, ArticleKey key, int number, ReviewDecision decision, string? note, CancellationToken ct) =>
        decision == ReviewDecision.Returned && string.IsNullOrWhiteSpace(note)
            ? throw new ArgumentException("Trả lại phải có ghi chú.", nameof(note))
            : repository.DecideAsync(campaignId, key, number, decision, decision == ReviewDecision.Returned ? note!.Trim() : null, ct);

    public Task<WrittenArticle?> EditAsync(Guid campaignId, ArticleKey key, WrittenArticle original, string? title, string? meta, string body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var edited = new WrittenArticle(
            0, Clean(title), Clean(meta), body.ReplaceLineEndings("\n").Trim(), original.PromptHash, original.AiName, original.Model, 0, 0, false, null, null, 0, clock.GetUtcNow().UtcDateTime)
        {
            Source = ArticleSource.Edited,
        };
        return repository.AddVersionAsync(campaignId, key, original.Number, edited, "", null, makeCurrent: true, onlyUndecided: false, ct);

        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.ReplaceLineEndings(" ").Trim();
    }

    public Task SaveSettingsAsync(Guid campaignId, ReviewSettings settings, CancellationToken ct) => repository.SaveReviewSettingsAsync(campaignId, settings, ct);

    public async Task<ArticleScore> JudgeSampleAsync(string text, ReviewGuide guide, AiModelChoice model, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(model);
        var reply = await ai.GenerateAsync(model, StyleJudge.JudgePrompt(guide, text, null, social: false), ct);
        return StyleJudge.Read(reply.Text, guide, text, null, false, model.Name, clock.GetUtcNow().UtcDateTime)
            ?? throw new AiException($"{model.Name} trả lời không đúng dạng yêu cầu.");
    }
}
