using System.Runtime.CompilerServices;
using System.Threading.Channels;
using ContentFactory.Ai;
using ContentFactory.ContentGeneration.Domain;

namespace ContentFactory.ContentGeneration.Application;

public sealed class ArticleWritingService(IWrittenArticleRepository repository, IAiTextClient ai, IEnabledAiModels models, TimeProvider clock) : IArticleWritingService
{
    /// <summary>Quá thời hạn này mà không gia hạn thì coi như app đang viết đã tắt.</summary>
    internal static readonly TimeSpan Lease = TimeSpan.FromSeconds(90);

    public IReadOnlyList<AiModelChoice> ListAiModels() => models.ListEnabled();

    public async Task<WritingState> GetAsync(Guid campaignId, CancellationToken ct)
    {
        var articles = await repository.ListAsync(campaignId, ct);
        if (articles.Any(a => a.Status == ArticleStatus.Writing) && !await IsBeingWrittenAsync(campaignId, ct))
        {
            // App viết dở đã tắt: bài sẽ được viết lại từ đầu.
            articles = [.. articles.Select(a => a.Status == ArticleStatus.Writing ? a with { Status = ArticleStatus.Waiting } : a)];
        }

        return new WritingState(articles, await repository.GetSpendAsync(campaignId, ct), await repository.GetSettingsAsync(campaignId, ct));
    }

    public WritingEstimate Estimate(WritingState state, IReadOnlyList<ArticleJob> jobs, AiModelChoice model)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(model);
        var estimator = new CostEstimator(state.Articles, model);
        var estimates = jobs.Select(estimator.For).ToList();
        return new WritingEstimate(estimates.Sum(e => e.Tokens), model.HasPrice ? estimates.Sum(e => e.Usd ?? 0) : null);
    }

    public IReadOnlyDictionary<ArticleKey, IReadOnlyList<string>> Check(IReadOnlyList<ArticleRecord> articles)
    {
        ArgumentNullException.ThrowIfNull(articles);
        var written = articles.Where(a => a.Current is not null).Select(a => (a.Job, Text: new ArticleText(a.Current!.Title, a.Current.Meta, a.Current.Body))).ToList();
        var duplicates = ArticleChecks.FindDuplicates([.. written.Select(w => w.Text)]);
        return written.Select((w, i) => (w.Job.Key, Notes: (IReadOnlyList<string>)
            [
                .. ArticleChecks.Inspect(w.Text, w.Job.MainKeyword, w.Job.WordCount, w.Job.Social),
                .. duplicates.TryGetValue(i, out var other) ? [$"Trùng nhiều với bài \"{written[other].Text.Title ?? $"số {written[other].Job.Position + 1}"}\""] : Array.Empty<string>(),
            ])).ToDictionary(n => n.Key, n => n.Notes);
    }

    public async IAsyncEnumerable<WritingEvent> WriteAsync(
        Guid campaignId, IReadOnlyList<ArticleJob> jobs, AiModelChoice model, WritingSettings settings, CancellationToken pause, [EnumeratorCancellation] CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.CapUsd is not null && !model.HasPrice)
        {
            yield return new WritingEnded(WritingEnd.Halted, $"Chưa nhập giá token của {model.Name} nên không tính được mức trần bằng tiền. Vào Cài đặt → AI để nhập.");
            yield break;
        }

        var events = Channel.CreateUnbounded<WritingEvent>();
        var run = new WritingRun(repository, ai, clock, campaignId, jobs, model, settings, events.Writer, pause, stop);
        // Chạy nền để giao diện không phải chờ cơ sở dữ liệu và AI.
        var work = Task.Run(run.ExecuteAsync, CancellationToken.None);
        // Không truyền token: bài đang dở phải được trả về trạng thái chờ trước khi kết thúc.
        await foreach (var item in events.Reader.ReadAllAsync(CancellationToken.None))
        {
            yield return item;
        }

        await work;
    }

    public Task<bool> IsBeingWrittenAsync(Guid campaignId, CancellationToken ct) => repository.HasLiveWriterAsync(campaignId, clock.GetUtcNow().UtcDateTime, ct);

    public Task<int> CountWrittenAsync(Guid campaignId, Guid? topicId, CancellationToken ct) => repository.CountWrittenAsync(campaignId, topicId, ct);

    public Task DeleteAsync(Guid campaignId, Guid? topicId, CancellationToken ct) => repository.DeleteAsync(campaignId, topicId, ct);

    public Task<IReadOnlyList<WrittenArticle>> ListVersionsAsync(Guid campaignId, ArticleKey key, CancellationToken ct) => repository.ListVersionsAsync(campaignId, key, ct);
}

/// <summary>Ước tính token và tiền của một bài từ các bài đã viết; chưa có bài nào thì dùng hệ số thận trọng.</summary>
internal sealed class CostEstimator
{
    private const int DefaultWords = 1200;
    private const double CautiousTokensPerWord = 6;
    private const double CharsPerToken = 2.5;

    private readonly AiModelChoice _model;
    private double _words;
    private double _tokens;

    public CostEstimator(IEnumerable<ArticleRecord> written, AiModelChoice model)
    {
        _model = model;
        foreach (var article in written)
        {
            if (article.Current is { } current && current.Model == model.Model)
            {
                Learn(article.Job, current.OutputTokens);
            }
        }
    }

    public void Learn(ArticleJob job, long outputTokens)
    {
        _words += job.WordCount ?? DefaultWords;
        _tokens += outputTokens;
    }

    public (long Tokens, decimal? Usd) For(ArticleJob job)
    {
        var output = (long)Math.Ceiling((job.WordCount ?? DefaultWords) * (_words > 0 ? _tokens / _words : CautiousTokensPerWord));
        var input = TokensIn(job.System) + TokensIn(job.User);
        return (input + output, Price(_model, input, output));
    }

    public static long TokensIn(string text) => (long)Math.Ceiling(text.Length / CharsPerToken);

    public static decimal? Price(AiModelChoice model, long input, long output) =>
        model.HasPrice ? ((input * model.InputPrice!.Value) + (output * model.OutputPrice!.Value)) / 1_000_000m : null;
}
