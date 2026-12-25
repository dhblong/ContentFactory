using ContentFactory.BuildingBlocks.Results;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Campaigns.Application;

public interface ICampaignService
{
    Task<IReadOnlyList<CampaignSummaryDto>> ListAsync(CancellationToken ct);

    Task<Result<CampaignDto>> GetAsync(Guid id, CancellationToken ct);

    Task<Result<CampaignDto>> CreateAsync(CampaignDetailsInput input, CancellationToken ct);

    Task<Result<CampaignDto>> UpdateDetailsAsync(Guid id, int expectedVersion, CampaignDetailsInput input, CancellationToken ct);

    Task<Result<TopicImportResult>> AddTopicsAsync(Guid id, int expectedVersion, string text, CancellationToken ct);

    /// <summary>Sửa bài đã có và thêm bài mới trong một lần lưu; một bài không hợp lệ thì không lưu gì.</summary>
    Task<Result<CampaignDto>> SaveArticlesAsync(Guid id, int expectedVersion, IReadOnlyList<ArticleInput> articles, CancellationToken ct);

    /// <summary>Từ khóa chính ở các chiến dịch khác, không tính chiến dịch đã hủy.</summary>
    Task<IReadOnlyList<UsedKeyword>> ListUsedKeywordsAsync(Guid exceptCampaignId, CancellationToken ct);

    Task<Result<CampaignDto>> RemoveTopicAsync(Guid id, int expectedVersion, Guid topicId, CancellationToken ct);

    Task<Result<CampaignDto>> ClearTopicsAsync(Guid id, int expectedVersion, CancellationToken ct);

    Task<Result<CampaignDto>> ChangeStateAsync(Guid id, int expectedVersion, CampaignAction action, CancellationToken ct);

    Task<Result> DeleteAsync(Guid id, CancellationToken ct);
}
