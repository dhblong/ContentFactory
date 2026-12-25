using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.BusinessFacts.Domain;

public static class BusinessFactErrors
{
    public static readonly Error NameRequired = new("BusinessFact.NameRequired", "Hãy nhập tên hồ sơ.");
    public static readonly Error NameTooLong = new("BusinessFact.NameTooLong", $"Tên hồ sơ tối đa {BusinessFactRules.MaxProfileNameLength} ký tự.");
    public static readonly Error NameTaken = new("BusinessFact.NameTaken", "Đã có hồ sơ tên này.");
    public static readonly Error NotFound = new("BusinessFact.NotFound", "Hồ sơ hoặc mục thông tin này không còn tồn tại.");
    public static readonly Error InfoTooLong = new("BusinessFact.InfoTooLong", $"Mỗi ô thông tin chung tối đa {BusinessFactRules.MaxInfoLength} ký tự.");
    public static readonly Error FactNameRequired = new("BusinessFact.FactNameRequired", "Hãy nhập tên mục thông tin.");
    public static readonly Error FactNameTooLong = new("BusinessFact.FactNameTooLong", $"Tên mục tối đa {BusinessFactRules.MaxFactNameLength} ký tự.");
    public static readonly Error ContentRequired = new("BusinessFact.ContentRequired", "Mục thông tin chưa có nội dung.");
    public static readonly Error ContentTooLong = new("BusinessFact.ContentTooLong", $"Nội dung mục tối đa {BusinessFactRules.MaxContentLength:N0} ký tự.");
    public static readonly Error UsedForTooLong = new("BusinessFact.UsedForTooLong", $"Phần \"Dùng cho\" tối đa {BusinessFactRules.MaxUsedForLength:N0} ký tự.");
    public static readonly Error LinkInvalid = new("BusinessFact.LinkInvalid", $"Link không hợp lệ. Link cần có dạng https://… và tối đa {BusinessFactRules.MaxLinkLength} ký tự.");
    public static readonly Error DocumentRequired = new("BusinessFact.DocumentRequired", "Hãy dán hoặc lấy nội dung tài liệu trước.");
    public static readonly Error DocumentTooLong = new("BusinessFact.DocumentTooLong", $"Tài liệu tối đa {BusinessFactRules.MaxDocumentLength:N0} ký tự. Hãy chia nhỏ rồi thử lại.");
}
