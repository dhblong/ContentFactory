using System.Runtime.CompilerServices;
using ContentFactory.Ai;
using ContentFactory.BuildingBlocks.Results;
using ContentFactory.BusinessFacts.Application;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Bản trong bộ nhớ; đặt <see cref="NextError"/> để lệnh kế tiếp có trả Result bị lỗi.</summary>
internal sealed class FakeBusinessFactService : IBusinessFactService
{
    public DateOnly Today { get; set; } = new(2026, 12, 25);

    public List<AiModelChoice> AiModels { get; } = [new("Gemini", AiKind.Gemini, "k", "flash", "", true)];

    public List<BusinessProfileDto> Profiles { get; } = [];

    public Dictionary<Guid, List<FactDto>> Facts { get; } = [];

    public Queue<ExtractionLot> Lots { get; } = [];

    /// <summary>Khi đặt, dừng trước phần thứ hai cho tới khi xong hoặc bị hủy.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public Error? NextError { get; set; }

    public BusinessProfileDto Seed(string name, params FactInput[] facts)
    {
        var profile = new BusinessProfileDto(Guid.NewGuid(), name, BusinessInfo.Empty, facts.Length);
        Profiles.Add(profile);
        Facts[profile.Id] = [.. facts.Select(f => new FactDto(Guid.NewGuid(), f))];
        return profile;
    }

    private Result<T> Reply<T>(Func<T> value)
    {
        var error = NextError;
        NextError = null;
        return error is null ? Result.Success(value()) : Result.Failure<T>(error);
    }

    public IReadOnlyList<AiModelChoice> ListAiModels() => [.. AiModels];

    public Task<IReadOnlyList<BusinessProfileDto>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<BusinessProfileDto>>([.. Profiles]);

    public Task<ProfileFacts?> LoadAsync(Guid id, CancellationToken ct) => Task.FromResult(
        Profiles.FirstOrDefault(p => p.Id == id) is { } p ? new ProfileFacts(p.Name, p.Info, [.. Facts[id]], Today) : null);

    public Task<Result<BusinessProfileDto>> CreateAsync(string name, CancellationToken ct) => Task.FromResult(Reply(() => Seed(name)));

    public Task<Result<string>> RenameAsync(Guid id, string name, CancellationToken ct) => Task.FromResult(Reply(name.Trim));

    public Task<Result<BusinessInfo>> SaveInfoAsync(Guid id, BusinessInfo info, CancellationToken ct) => Task.FromResult(Reply(() =>
    {
        var index = Profiles.FindIndex(p => p.Id == id);
        Profiles[index] = Profiles[index] with { Info = info };
        return info;
    }));

    public Task DeleteAsync(Guid id, CancellationToken ct) => Task.FromResult(Profiles.RemoveAll(p => p.Id == id));

    public Task<IReadOnlyList<FactDto>> ListFactsAsync(Guid profileId, CancellationToken ct) => Task.FromResult<IReadOnlyList<FactDto>>([.. Facts[profileId]]);

    public Task<Result<FactDto>> AddFactAsync(Guid profileId, FactInput input, CancellationToken ct) => Task.FromResult(Reply(() =>
    {
        var fact = new FactDto(Guid.NewGuid(), input);
        Facts[profileId].Add(fact);
        return fact;
    }));

    public Task<Result<FactDto>> UpdateFactAsync(Guid id, FactInput input, CancellationToken ct) => Task.FromResult(Reply(() =>
    {
        var list = Facts.Values.Single(l => l.Any(f => f.Id == id));
        return list[list.FindIndex(f => f.Id == id)] = new FactDto(id, input);
    }));

    public Task DeleteFactAsync(Guid id, CancellationToken ct) => Task.FromResult(Facts.Values.Sum(l => l.RemoveAll(f => f.Id == id)));

    public Result CheckDocument(string document) => Result.Success();

    public async IAsyncEnumerable<ExtractionLot> ExtractAsync(string document, AiModelChoice model, [EnumeratorCancellation] CancellationToken ct)
    {
        while (Lots.TryDequeue(out var lot))
        {
            if (lot.Number > 1 && Gate is not null)
            {
                await Gate.Task.WaitAsync(ct);
            }

            yield return lot;
        }
    }
}
