using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.Tests;

/// <summary>Minimal in-memory stand-in; set <see cref="NextError"/> to make the next call fail.</summary>
internal sealed class FakeCampaignService : ICampaignService
{
    private readonly Dictionary<Guid, CampaignDto> _store = [];
    private DateTimeOffset _now = new(2026, 12, 19, 8, 0, 0, TimeSpan.Zero);

    public Error? NextError { get; set; }

    public List<string> Calls { get; } = [];

    public string? LastTopicsText { get; private set; }

    /// <summary>Each queued gate holds back one ListAsync call; its result is the data as it was when the call started.</summary>
    public Queue<TaskCompletionSource> ListGates { get; } = [];

    public void SetStyle(Guid id, Guid styleId) => _store[id] = _store[id] with { WritingStyleId = styleId };

    public CampaignDto Seed(string name, CampaignState state = CampaignState.Draft, params string[] topics)
    {
        var dto = New(new CampaignDetailsInput(name, null, CampaignContentType.Seo, "vi", null, 1)) with
        {
            State = state,
            CanDelete = state is CampaignState.Draft or CampaignState.Cancelled,
            Topics = [.. topics.Select((t, i) => new TopicDto(Guid.NewGuid(), t, i))],
        };
        _store[dto.Id] = dto;
        return dto;
    }

    public async Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct)
    {
        Calls.Add(nameof(ListAsync));
        IReadOnlyList<CampaignSummaryDto> snapshot =
            [.. _store.Values.OrderByDescending(c => c.UpdatedAt).Select(c => new CampaignSummaryDto(c.Id, c.Name, c.ContentType, c.State, c.Topics.Count, c.VariantsPerTopic, c.UpdatedAt))];
        if (ListGates.TryDequeue(out var gate))
        {
            await gate.Task;
        }

        return snapshot;
    }

    public Task<Result<CampaignDto>> GetAsync(Guid id, CancellationToken ct) =>
        Run(nameof(GetAsync), () => _store[id]);

    public Task<Result<CampaignDto>> CreateAsync(CampaignDetailsInput input, CancellationToken ct) =>
        Run(nameof(CreateAsync), () => _store[Guid.Empty] = New(input), moveFromEmpty: true);

    public Task<Result<CampaignDto>> UpdateDetailsAsync(Guid id, int expectedVersion, CampaignDetailsInput input, CancellationToken ct) =>
        Run(nameof(UpdateDetailsAsync), () => Bump(id, expectedVersion, c => c with { Name = input.Name, Goal = input.Goal, ContentType = input.ContentType, Language = input.Language, Tone = input.Tone, VariantsPerTopic = input.VariantsPerTopic, WritingStyleId = input.WritingStyleId, BusinessProfileId = input.BusinessProfileId }));

    public async Task<Result<TopicImportResult>> AddTopicsAsync(Guid id, int expectedVersion, string text, CancellationToken ct)
    {
        LastTopicsText = text;
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var result = await Run(nameof(AddTopicsAsync), () => Bump(id, expectedVersion, c => c with
        {
            Topics = [.. c.Topics, .. lines.Select((t, i) => new TopicDto(Guid.NewGuid(), t, c.Topics.Count + i))],
        }));
        return result.IsSuccess
            ? Result.Success(new TopicImportResult(result.Value, lines.Length, 2, 1))
            : Result.Failure<TopicImportResult>(result.Error);
    }

    public List<UsedKeyword> UsedKeywords { get; } = [];

    public Task<IReadOnlyList<UsedKeyword>> ListUsedKeywordsAsync(Guid exceptCampaignId, CancellationToken ct) => Task.FromResult<IReadOnlyList<UsedKeyword>>([.. UsedKeywords]);

    public Task<Result<CampaignDto>> SaveArticlesAsync(Guid id, int expectedVersion, IReadOnlyList<ArticleInput> articles, CancellationToken ct) =>
        Run(nameof(SaveArticlesAsync), () => Bump(id, expectedVersion, c => c with
        {
            Topics =
            [
                .. c.Topics.Select(t => articles.FirstOrDefault(a => a.TopicId == t.Id) is { } a ? t with { Text = a.Title, Plan = a.Plan } : t),
                .. articles.Where(a => a.TopicId is null).Select((a, i) => new TopicDto(Guid.NewGuid(), a.Title, c.Topics.Count + i, a.Plan)),
            ],
        }));

    public Task<int> CountByBusinessProfileAsync(Guid profileId, CancellationToken ct) => Task.FromResult(_store.Values.Count(c => c.BusinessProfileId == profileId));

    public Task<Result<CampaignDto>> SetTopicFactsAsync(Guid id, int expectedVersion, Guid topicId, TopicFactsDto facts, CancellationToken ct) =>
        Run(nameof(SetTopicFactsAsync), () => Bump(id, expectedVersion, c => c with { Topics = [.. c.Topics.Select(t => t.Id == topicId ? t with { Facts = facts } : t)] }));

    public Task<Result<CampaignDto>> RemoveTopicAsync(Guid id, int expectedVersion, Guid topicId, CancellationToken ct) =>
        Run(nameof(RemoveTopicAsync), () => Bump(id, expectedVersion, c => c with { Topics = [.. c.Topics.Where(t => t.Id != topicId)] }));

    public Task<Result<CampaignDto>> ClearTopicsAsync(Guid id, int expectedVersion, CancellationToken ct) =>
        Run(nameof(ClearTopicsAsync), () => Bump(id, expectedVersion, c => c with { Topics = [] }));

    public Task<Result<CampaignDto>> ChangeStateAsync(Guid id, int expectedVersion, CampaignAction action, CancellationToken ct) =>
        Run($"{nameof(ChangeStateAsync)}:{action}", () => Bump(id, expectedVersion, c =>
        {
            var state = action switch
            {
                CampaignAction.MarkReady => CampaignState.Ready,
                CampaignAction.BackToDraft => CampaignState.Draft,
                CampaignAction.Cancel => CampaignState.Cancelled,
                CampaignAction.Start or CampaignAction.Resume => CampaignState.Running,
                CampaignAction.Pause => CampaignState.Paused,
                CampaignAction.Complete => CampaignState.Completed,
                _ => c.State,
            };
            return c with { State = state, CanDelete = state is CampaignState.Draft or CampaignState.Cancelled };
        }));

    public Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        Calls.Add(nameof(DeleteAsync));
        if (TakeError() is { } error)
        {
            return Task.FromResult(Result.Failure(error));
        }

        _store.Remove(id);
        return Task.FromResult(Result.Success());
    }

    private Task<Result<CampaignDto>> Run(string call, Func<CampaignDto> action, bool moveFromEmpty = false)
    {
        Calls.Add(call);
        if (TakeError() is { } error)
        {
            return Task.FromResult(Result.Failure<CampaignDto>(error));
        }

        CampaignDto dto;
        try
        {
            dto = action();
        }
        catch (ConflictSignal)
        {
            return Task.FromResult(Result.Failure<CampaignDto>(new Error(CampaignErrorCodes.ConcurrencyConflict, "Chiến dịch đã được thay đổi ở nơi khác.")));
        }

        if (moveFromEmpty)
        {
            _store.Remove(Guid.Empty);
            _store[dto.Id] = dto;
        }

        return Task.FromResult(Result.Success(dto));
    }

    private Error? TakeError()
    {
        var error = NextError;
        NextError = null;
        return error;
    }

    /// <summary>Changes the stored campaign as another window would, so the editor holds a stale version.</summary>
    public void SimulateExternalChange(Guid id, string newName) => Bump(id, _store[id].Version, c => c with { Name = newName });

    private CampaignDto Bump(Guid id, int expectedVersion, Func<CampaignDto, CampaignDto> change)
    {
        if (_store[id].Version != expectedVersion)
        {
            throw new ConflictSignal();
        }

        _now = _now.AddMinutes(1);
        var updated = change(_store[id]) with { Version = _store[id].Version + 1, UpdatedAt = _now };
        _store[id] = updated;
        return updated;
    }

    private CampaignDto New(CampaignDetailsInput input)
    {
        _now = _now.AddMinutes(1);
        return new CampaignDto(Guid.NewGuid(), input.Name, input.Goal, input.ContentType, input.Language, input.Tone, input.VariantsPerTopic, CampaignState.Draft, [], _now, _now, 0, true, input.WritingStyleId, input.BusinessProfileId);
    }

    private sealed class ConflictSignal : Exception;
}
