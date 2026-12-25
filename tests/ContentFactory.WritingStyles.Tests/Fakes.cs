using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.WritingStyles.Tests;

internal sealed class InMemoryRepository : IWritingStyleRepository
{
    public List<WritingStyleDto> Styles { get; } = [];

    public Dictionary<Guid, List<SampleDto>> Samples { get; } = [];

    public Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<WritingStyleDto>>([.. Styles]);

    public Task AddAsync(Guid id, string name, DateTime now, CancellationToken ct)
    {
        Styles.Add(new WritingStyleDto(id, name, StyleGuide.Empty, 0));
        Samples[id] = [];
        return Task.CompletedTask;
    }

    public Task<bool> RenameAsync(Guid id, string name, DateTime now, CancellationToken ct) => Change(id, s => s with { Name = name });

    public Task DeleteAsync(Guid id, CancellationToken ct) => Task.FromResult(Styles.RemoveAll(s => s.Id == id));

    public Task<bool> SaveGuideAsync(Guid id, StyleGuide guide, DateTime now, CancellationToken ct) => Change(id, s => s with { Guide = guide });

    public Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SampleDto>>([.. Samples.GetValueOrDefault(styleId, [])]);

    public Task AddSampleAsync(Guid styleId, SampleDto sample, DateTime now, CancellationToken ct)
    {
        Samples[styleId].Add(sample);
        return Task.CompletedTask;
    }

    public Task<bool> UpdateSampleAsync(Guid id, SampleInput input, int wordCount, DateTime now, CancellationToken ct) =>
        ChangeSample(id, s => s with { Title = input.Title, Content = input.Content, Source = input.Source, WordCount = wordCount });

    public Task<bool> SetIncludedAsync(Guid id, bool included, CancellationToken ct) => ChangeSample(id, s => s with { Included = included });

    public Task DeleteSampleAsync(Guid id, CancellationToken ct) => Task.FromResult(Samples.Values.Sum(l => l.RemoveAll(s => s.Id == id)));

    private Task<bool> Change(Guid id, Func<WritingStyleDto, WritingStyleDto> change)
    {
        var index = Styles.FindIndex(s => s.Id == id);
        if (index >= 0)
        {
            Styles[index] = change(Styles[index]);
        }

        return Task.FromResult(index >= 0);
    }

    private Task<bool> ChangeSample(Guid id, Func<SampleDto, SampleDto> change)
    {
        foreach (var list in Samples.Values)
        {
            var index = list.FindIndex(s => s.Id == id);
            if (index >= 0)
            {
                list[index] = change(list[index]);
                return Task.FromResult(true);
            }
        }

        return Task.FromResult(false);
    }
}

internal sealed class FakeAnalyzer : IStyleAnalyzer
{
    public Exception? Error { get; set; }

    public IReadOnlyList<string> LastSamples { get; private set; } = [];

    public Task<StyleGuide> AnalyzeAsync(IReadOnlyList<string> samples, AiModelChoice model, CancellationToken ct)
    {
        LastSamples = samples;
        return Error is null ? Task.FromResult(StyleGuide.Empty with { Tone = "thân thiện" }) : Task.FromException<StyleGuide>(Error);
    }

    public StyleBrief? LastBrief { get; private set; }

    public Task<StyleGuide> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct)
    {
        LastBrief = brief;
        return AnalyzeAsync([], model, ct);
    }
}

internal sealed class FakePages : IArticlePageSource
{
    public List<Uri> Loaded { get; } = [];

    public Result<ArticlePage>? Reply { get; set; }

    public Task<Result<ArticlePage>> LoadAsync(Uri url, CancellationToken ct)
    {
        Loaded.Add(url);
        return Task.FromResult(Reply ?? Result.Success(new ArticlePage(url, "<article>" + string.Concat(Enumerable.Repeat("<p>đèn ngủ gỗ đẹp</p>", 40)) + "</article>")));
    }
}

internal sealed class NoModels : IEnabledAiModels
{
    public IReadOnlyList<AiModelChoice> ListEnabled() => [];
}

internal sealed class FakeAi(string reply) : IAiJsonClient
{
    public string LastPrompt { get; private set; } = "";

    public bool Supports(AiKind kind) => true;

    public Task<string> GenerateJsonAsync<TReply>(AiModelChoice model, string prompt, string schema, CancellationToken ct)
        where TReply : class, new()
    {
        LastPrompt = prompt;
        return Task.FromResult(reply);
    }
}
