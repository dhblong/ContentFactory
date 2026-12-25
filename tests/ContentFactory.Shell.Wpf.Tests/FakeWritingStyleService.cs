using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.WritingStyles.Application;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Bản trong bộ nhớ; đặt <see cref="NextError"/> để lệnh kế tiếp có trả Result bị lỗi.</summary>
internal sealed class FakeWritingStyleService : IWritingStyleService
{
    private static readonly SampleInput Read = new("Bài lấy về", "Nội dung lấy về", "https://f20.vn/bai");

    public List<AiModelChoice> AiModels { get; } = [];

    public List<WritingStyleDto> Styles { get; } = [];

    public Dictionary<Guid, List<SampleDto>> Samples { get; } = [];

    public Error? NextError { get; set; }

    public StyleGuide Analysis { get; set; } = StyleGuide.Empty;

    public int Shortened { get; set; }

    /// <summary>Khi đặt, lấy bài và phân tích chờ tới khi task này xong hoặc bị hủy.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public WritingStyleDto Seed(string name, StyleGuide? guide = null, params string[] samples)
    {
        var style = new WritingStyleDto(Guid.NewGuid(), name, guide ?? StyleGuide.Empty, samples.Length);
        Styles.Add(style);
        Samples[style.Id] = [.. samples.Select(s => new SampleDto(Guid.NewGuid(), s, $"Nội dung {s}", null, true, 1_200))];
        return style;
    }

    private Result<T> Reply<T>(Func<T> value)
    {
        var error = NextError;
        NextError = null;
        return error is null ? Result.Success(value()) : Result.Failure<T>(error);
    }

    public IReadOnlyList<AiModelChoice> ListAiModels() => [.. AiModels];

    public Task<IReadOnlyList<WritingStyleDto>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<WritingStyleDto>>([.. Styles]);

    public Task<Result<WritingStyleDto>> CreateAsync(string name, CancellationToken ct) => Task.FromResult(Reply(() => Seed(name)));

    public Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct) => Task.FromResult(Reply(name.Trim));

    public Task DeleteAsync(Guid id, CancellationToken ct) => Task.FromResult(Styles.RemoveAll(s => s.Id == id));

    public Task<Result<StyleGuide>> SaveGuideAsync(Guid id, StyleGuide guide, CancellationToken ct) => Task.FromResult(Reply(() =>
    {
        var index = Styles.FindIndex(s => s.Id == id);
        Styles[index] = Styles[index] with { Guide = guide };
        return guide;
    }));

    public Task<IReadOnlyList<SampleDto>> ListSamplesAsync(Guid styleId, CancellationToken ct) => Task.FromResult<IReadOnlyList<SampleDto>>([.. Samples[styleId]]);

    public Task<Result<SampleDto>> AddSampleAsync(Guid styleId, SampleInput input, CancellationToken ct) => Task.FromResult(Reply(() =>
    {
        var sample = new SampleDto(Guid.NewGuid(), input.Title, input.Content, input.Source, true, 3);
        Samples[styleId].Add(sample);
        return sample;
    }));

    public Task<Result> UpdateSampleAsync(Guid id, SampleInput input, CancellationToken ct) =>
        Change(id, s => s with { Title = input.Title, Content = input.Content, Source = input.Source });

    public Task<Result> SetIncludedAsync(Guid id, bool included, CancellationToken ct) => Change(id, s => s with { Included = included });

    private Task<Result> Change(Guid id, Func<SampleDto, SampleDto> change) => Task.FromResult<Result>(Reply(() =>
    {
        var list = Samples.Values.Single(l => l.Any(s => s.Id == id));
        var index = list.FindIndex(s => s.Id == id);
        return list[index] = change(list[index]);
    }));

    public Task DeleteSampleAsync(Guid id, CancellationToken ct) => Task.FromResult(Samples.Values.Sum(l => l.RemoveAll(s => s.Id == id)));

    public Task<Result<SampleInput>> ReadFileAsync(string path, CancellationToken ct) => Task.FromResult(Reply(() => Read with { Source = path }));

    public async Task<Result<SampleInput>> ReadUrlAsync(string url, CancellationToken ct)
    {
        await (Gate?.Task.WaitAsync(ct) ?? Task.CompletedTask);
        return Reply(() => Read);
    }

    public async Task<Result<StyleAnalysis>> AnalyzeAsync(Guid styleId, AiModelChoice model, CancellationToken ct)
    {
        await (Gate?.Task.WaitAsync(ct) ?? Task.CompletedTask);
        return Reply(() => new StyleAnalysis(Analysis, Samples[styleId].Count(s => s.Included), Shortened));
    }

    public StyleBrief? LastBrief { get; private set; }

    public async Task<Result<StyleGuide>> SuggestAsync(StyleBrief brief, AiModelChoice model, CancellationToken ct)
    {
        LastBrief = brief;
        await (Gate?.Task.WaitAsync(ct) ?? Task.CompletedTask);
        return Reply(() => Analysis);
    }
}
