using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Campaigns.Domain;

public static class CampaignErrors
{
    public static readonly Error NameRequired = new("Campaign.NameRequired", "Tên chiến dịch là bắt buộc.");
    public static readonly Error NameTooLong = new("Campaign.NameTooLong", $"Tên chiến dịch tối đa {Campaign.MaxNameLength} ký tự.");
    public static readonly Error GoalTooLong = new("Campaign.GoalTooLong", $"Mục tiêu tối đa {Campaign.MaxGoalLength} ký tự.");
    public static readonly Error ToneTooLong = new("Campaign.ToneTooLong", $"Giọng văn tối đa {Campaign.MaxToneLength} ký tự.");
    public static readonly Error LanguageInvalid = new("Campaign.LanguageInvalid", "Mã ngôn ngữ không hợp lệ (ví dụ: vi, en-US).");
    public static readonly Error VariantsOutOfRange = new("Campaign.VariantsOutOfRange", $"Số biến thể phải từ {Campaign.MinVariants} đến {Campaign.MaxVariants}.");
    public static readonly Error TopicTooLong = new("Campaign.TopicTooLong", $"Mỗi chủ đề tối đa {Campaign.MaxTopicLength} ký tự; không thêm chủ đề nào.");
    public static readonly Error NoTopics = new("Campaign.NoTopics", "Cần ít nhất một chủ đề trước khi đánh dấu sẵn sàng.");
    public static readonly Error NotEditable = new("Campaign.NotEditable", "Chỉ sửa được chiến dịch ở trạng thái Nháp.");
    public static readonly Error InvalidTransition = new("Campaign.InvalidTransition", "Không thể chuyển chiến dịch sang trạng thái này.");
    public static readonly Error TopicNotFound = new("Campaign.TopicNotFound", "Không tìm thấy chủ đề.");
    public static readonly Error NotFound = new("Campaign.NotFound", "Không tìm thấy chiến dịch.");
    public static readonly Error CannotDelete = new("Campaign.CannotDelete", "Chỉ xóa được chiến dịch ở trạng thái Nháp hoặc Đã hủy.");
    public static readonly Error ConcurrencyConflict = new("Campaign.ConcurrencyConflict", "Chiến dịch đã được thay đổi ở nơi khác. Hãy tải lại rồi thử lại.");
}
