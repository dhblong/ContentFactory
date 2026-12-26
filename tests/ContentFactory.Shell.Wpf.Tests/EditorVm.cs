using System.Runtime.CompilerServices;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.ContentGeneration.Application;
using ContentFactory.ContentGeneration.Tests;
using ContentFactory.Markup;
using ContentFactory.PromptEngine.Application;
using ContentFactory.Shell.Wpf.Services;
using ContentFactory.Shell.Wpf.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ContentFactory.Shell.Wpf.Tests;

internal static class EditorVm
{
    public static CampaignEditorViewModel Create(
        ICampaignService service, IDialogService dialogs, FakeKeywordService? keywords = null, FakeArticlePlanner? planner = null, FakePromptBuilder? prompts = null, FakeWritingStyleService? styles = null,
        IArticleWritingService? writing = null, FakeKeepAwake? keepAwake = null, IArticleReviewService? reviews = null, FakeBusinessFactService? facts = null) =>
        new(service, dialogs, keywords ??= new(), planner ?? new(), new ArticlePromptComposer(prompts ?? new(), styles ?? new(), facts ?? new(), keywords), writing ?? NoWriting(), reviews ?? NoReview(),
            new ServiceCollection().AddMarkup().BuildServiceProvider().GetRequiredService<IMarkupConverter>(), keepAwake ?? new());

    public static BusinessFactsViewModel Facts(IDialogService? dialogs = null) =>
        new(new FakeBusinessFactService(), new FakeWritingStyleService(), new FakeCampaignService(), dialogs ?? new FakeDialogService());

    public static PromptTemplatesViewModel Templates(IDialogService? dialogs = null) =>
        new(new FakePromptTemplates(), new ArticlePromptComposer(new FakePromptBuilder(), new FakeWritingStyleService(), new FakeBusinessFactService(), new FakeKeywordService()),
            new FakeCampaignService(), NoWriting(), dialogs ?? new FakeDialogService());

    public static IArticleReviewService NoReview(IAiTextClient? ai = null) => new ArticleReviewService(new MemoryRepository(), ai ?? new QueueAi(), new JumpingClock());

    /// <summary>Chưa có bài nào được viết.</summary>
    public static IArticleWritingService NoWriting()
    {
        var ai = new ScriptedAi();
        return new ArticleWritingService(new MemoryRepository(), ai, ai, new JumpingClock());
    }
}

internal sealed class FakeKeepAwake : IKeepAwake
{
    public List<bool> Calls { get; } = [];

    public void Set(bool awake) => Calls.Add(awake);
}

internal sealed class FakeArticlePlanner : IArticlePlanningService
{
    public List<AiModelChoice> AiModels { get; } = [new("Gemini", AiKind.Gemini, "k", "flash", "", true)];

    /// <summary>Kết quả của từng lần gọi.</summary>
    public Queue<ArticlePlanLot[]> Runs { get; } = [];

    public List<(IReadOnlyList<string> Keywords, IReadOnlyList<string> Known)> Calls { get; } = [];

    public string? TitleStyle { get; private set; }

    /// <summary>Khi đặt, dừng trước lô thứ hai cho tới khi xong hoặc bị hủy.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public IReadOnlyList<AiModelChoice> ListAiModels() => [.. AiModels];

    public async IAsyncEnumerable<ArticlePlanLot> PlanAsync(
        IReadOnlyList<string> keywords, IReadOnlyList<string> knownArticles, string titleStyle, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        Calls.Add((keywords, knownArticles));
        TitleStyle = titleStyle;
        foreach (var lot in Runs.Dequeue())
        {
            if (lot.Number > 1 && Gate is not null)
            {
                await Gate.Task.WaitAsync(ct);
            }

            yield return lot;
        }
    }
}

internal sealed class FakePromptBuilder : IArticlePromptBuilder
{
    public ArticlePromptSettings? Settings { get; private set; }

    public IReadOnlyList<ArticlePromptInput> Articles { get; private set; } = [];

    public PromptDraft? Draft { get; private set; }

    /// <summary>Số bản khác nhau; null là bản nào cũng khác.</summary>
    public int? Distinct { get; set; }

    public Error? NextError { get; set; }

    public Task<Result<IReadOnlyList<ArticlePrompt>>> BuildAsync(ArticlePromptSettings settings, IReadOnlyList<ArticlePromptInput> articles, CancellationToken ct, PromptDraft? draft = null)
    {
        (Settings, Articles, Draft) = (settings, articles, draft);
        return Task.FromResult(NextError is { } error
            ? Result.Failure<IReadOnlyList<ArticlePrompt>>(error)
            : Result.Success<IReadOnlyList<ArticlePrompt>>([.. articles.SelectMany((a, i) => Enumerable.Range(0, settings.Variants).Select(v => new ArticlePrompt(i, v, "Vai trò", $"Viết {a.Title} #{v % (Distinct ?? 20)}")))]));
    }
}
