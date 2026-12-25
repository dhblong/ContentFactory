using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Tests.Application;

/// <summary>Stores copies, like a database would, and enforces optimistic concurrency.</summary>
internal sealed class InMemoryCampaignRepository : ICampaignRepository
{
    private readonly Dictionary<Guid, Campaign> _store = [];

    public int Count => _store.Count;

    public Task<Campaign?> GetAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_store.TryGetValue(id, out var c) ? Copy(c, c.Version) : null);

    public Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CampaignSummaryDto>>(
            [.. _store.Values.OrderByDescending(c => c.UpdatedAt).Select(c => c.ToSummary())]);

    public Task<IReadOnlyList<UsedKeyword>> ListUsedKeywordsAsync(Guid exceptCampaignId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UsedKeyword>>([.. _store.Values
            .Where(c => c.Id != exceptCampaignId && c.Status != CampaignStatus.Cancelled)
            .SelectMany(c => c.Topics.Where(t => t.Plan?.MainKeyword is not null).Select(t => new UsedKeyword(t.Plan!.MainKeyword!, c.Name)))]);

    public Task<int> CountByBusinessProfileAsync(Guid profileId, CancellationToken ct) =>
        Task.FromResult(_store.Values.Count(c => c.BusinessProfileId == profileId && c.Status != CampaignStatus.Cancelled));

    public Task AddAsync(Campaign campaign, CancellationToken ct)
    {
        _store.Add(campaign.Id, Copy(campaign, campaign.Version));
        return Task.CompletedTask;
    }

    public Task<Result<int>> UpdateAsync(Campaign campaign, CancellationToken ct)
    {
        if (!_store.TryGetValue(campaign.Id, out var stored) || stored.Version != campaign.Version)
        {
            return Task.FromResult(Result.Failure<int>(CampaignErrors.ConcurrencyConflict));
        }

        var next = campaign.Version + 1;
        _store[campaign.Id] = Copy(campaign, next);
        return Task.FromResult(Result.Success(next));
    }

    public Task<bool> DeleteAsync(Guid id, CancellationToken ct) =>
        Task.FromResult(_store.TryGetValue(id, out var c) && c.CanDelete && _store.Remove(id));

    private static Campaign Copy(Campaign c, int version) => Campaign.Rehydrate(
        c.Id,
        new CampaignDetails(c.Name, c.Goal, c.ContentType, c.Language, c.Tone, c.VariantsPerTopic, c.WritingStyleId, c.BusinessProfileId),
        c.Status,
        c.Topics.ToList(),
        c.CreatedAt,
        c.UpdatedAt,
        version);
}
