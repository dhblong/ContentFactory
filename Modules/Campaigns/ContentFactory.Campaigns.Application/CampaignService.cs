using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Application;

public sealed class CampaignService(ICampaignRepository repository, TimeProvider clock) : ICampaignService
{
    public Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct) => repository.ListAsync(ct);

    public async Task<Result<CampaignDto>> GetAsync(Guid id, CancellationToken ct) =>
        await repository.GetAsync(id, ct) is { } campaign
            ? Result.Success(campaign.ToDto(campaign.Version))
            : Result.Failure<CampaignDto>(CampaignErrors.NotFound);

    public async Task<Result<CampaignDto>> CreateAsync(CampaignDetailsInput input, CancellationToken ct)
    {
        var created = Campaign.Create(input.ToDomain(), clock);
        if (created.IsFailure)
        {
            return Result.Failure<CampaignDto>(created.Error);
        }

        await repository.AddAsync(created.Value, ct);
        return Result.Success(created.Value.ToDto(created.Value.Version));
    }

    public Task<Result<CampaignDto>> UpdateDetailsAsync(Guid id, int expectedVersion, CampaignDetailsInput input, CancellationToken ct) =>
        MutateAsync(id, expectedVersion, c => c.UpdateDetails(input.ToDomain(), clock), ct);

    public async Task<Result<TopicImportResult>> AddTopicsAsync(Guid id, int expectedVersion, string text, CancellationToken ct)
    {
        TopicImport? import = null;
        var result = await MutateAsync(
            id,
            expectedVersion,
            c =>
            {
                var added = c.AddTopics(text, clock);
                import = added.IsSuccess ? added.Value : null;
                return added;
            },
            ct);

        return result.IsSuccess
            ? Result.Success(new TopicImportResult(result.Value, import!.Added, import.SkippedDuplicates, import.SkippedBlank))
            : Result.Failure<TopicImportResult>(result.Error);
    }

    public Task<Result<CampaignDto>> SaveArticlesAsync(Guid id, int expectedVersion, IReadOnlyList<ArticleInput> articles, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(articles);
        return MutateAsync(
            id,
            expectedVersion,
            campaign =>
            {
                foreach (var article in articles)
                {
                    if (article.TopicId is { } topicId && campaign.UpdateArticle(topicId, article.Title, article.Plan.ToDomain(), clock) is { IsFailure: true } failure)
                    {
                        return failure;
                    }
                }

                return campaign.AddArticles([.. articles.Where(a => a.TopicId is null).Select(a => (a.Title, a.Plan.ToDomain()))], clock);
            },
            ct);
    }

    public Task<IReadOnlyList<UsedKeyword>> ListUsedKeywordsAsync(Guid exceptCampaignId, CancellationToken ct) =>
        repository.ListUsedKeywordsAsync(exceptCampaignId, ct);

    public Task<int> CountByBusinessProfileAsync(Guid profileId, CancellationToken ct) => repository.CountByBusinessProfileAsync(profileId, ct);

    public Task<Result<CampaignDto>> SetTopicFactsAsync(Guid id, int expectedVersion, Guid topicId, TopicFactsDto facts, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return MutateAsync(id, expectedVersion, c => c.SetTopicFacts(topicId, facts.Pinned, facts.Excluded, clock), ct);
    }

    public Task<Result<CampaignDto>> RemoveTopicAsync(Guid id, int expectedVersion, Guid topicId, CancellationToken ct) =>
        MutateAsync(id, expectedVersion, c => c.RemoveTopic(topicId, clock), ct);

    public Task<Result<CampaignDto>> ClearTopicsAsync(Guid id, int expectedVersion, CancellationToken ct) =>
        MutateAsync(id, expectedVersion, c => c.ClearTopics(clock), ct);

    public Task<Result<CampaignDto>> ChangeStateAsync(Guid id, int expectedVersion, CampaignAction action, CancellationToken ct) =>
        MutateAsync(
            id,
            expectedVersion,
            c => action switch
            {
                CampaignAction.MarkReady => c.MarkReady(clock),
                CampaignAction.BackToDraft => c.BackToDraft(clock),
                CampaignAction.Start => c.Start(clock),
                CampaignAction.Pause => c.Pause(clock),
                CampaignAction.Resume => c.Resume(clock),
                CampaignAction.Complete => c.Complete(clock),
                CampaignAction.Cancel => c.Cancel(clock),
                _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
            },
            ct);

    public async Task<Result> DeleteAsync(Guid id, CancellationToken ct)
    {
        var campaign = await repository.GetAsync(id, ct);
        if (campaign is null)
        {
            return Result.Failure(CampaignErrors.NotFound);
        }

        if (!campaign.CanDelete)
        {
            return Result.Failure(CampaignErrors.CannotDelete);
        }

        return await repository.DeleteAsync(id, ct)
            ? Result.Success()
            : Result.Failure(CampaignErrors.CannotDelete);
    }

    private async Task<Result<CampaignDto>> MutateAsync(Guid id, int expectedVersion, Func<Campaign, Result> change, CancellationToken ct)
    {
        var campaign = await repository.GetAsync(id, ct);
        if (campaign is null)
        {
            return Result.Failure<CampaignDto>(CampaignErrors.NotFound);
        }

        if (campaign.Version != expectedVersion)
        {
            return Result.Failure<CampaignDto>(CampaignErrors.ConcurrencyConflict);
        }

        var changed = change(campaign);
        if (changed.IsFailure)
        {
            return Result.Failure<CampaignDto>(changed.Error);
        }

        var saved = await repository.UpdateAsync(campaign, ct);
        return saved.IsSuccess
            ? Result.Success(campaign.ToDto(saved.Value))
            : Result.Failure<CampaignDto>(saved.Error);
    }
}
