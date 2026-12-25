using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Campaigns.Domain;

namespace ContentFactory.Campaigns.Application;

public interface ICampaignRepository
{
    Task<Campaign?> GetAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct);

    /// <summary>Từ khóa chính ở các chiến dịch khác, không tính chiến dịch đã hủy.</summary>
    Task<IReadOnlyList<UsedKeyword>> ListUsedKeywordsAsync(Guid exceptCampaignId, CancellationToken ct);

    /// <summary>Không tính chiến dịch đã hủy.</summary>
    Task<int> CountByBusinessProfileAsync(Guid profileId, CancellationToken ct);

    Task AddAsync(Campaign campaign, CancellationToken ct);

    /// <summary>Saves when the stored version equals <c>campaign.Version</c>; returns the new version or ConcurrencyConflict.</summary>
    Task<Result<int>> UpdateAsync(Campaign campaign, CancellationToken ct);

    /// <summary>Deletes only while the stored campaign is Draft or Cancelled; returns false otherwise.</summary>
    Task<bool> DeleteAsync(Guid id, CancellationToken ct);
}
