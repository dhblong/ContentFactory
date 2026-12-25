using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.WritingStyles.Domain;

public static class WritingStyleErrors
{
    public static readonly Error NameRequired = new("WritingStyle.NameRequired", "Hãy nhập tên văn phong.");
    public static readonly Error NameTooLong = new("WritingStyle.NameTooLong", $"Tên văn phong tối đa {WritingStyleRules.MaxNameLength} ký tự.");
    public static readonly Error NameTaken = new("WritingStyle.NameTaken", "Đã có văn phong tên này.");
    public static readonly Error NotFound = new("WritingStyle.NotFound", "Văn phong hoặc bài mẫu này không còn tồn tại.");
    public static readonly Error ContentRequired = new("WritingStyle.ContentRequired", "Bài mẫu chưa có nội dung.");
    public static readonly Error ContentTooLong = new("WritingStyle.ContentTooLong", $"Bài mẫu tối đa {WritingStyleRules.MaxContentLength:N0} ký tự.");
    public static readonly Error FieldTooLong = new("WritingStyle.FieldTooLong", $"Mỗi mục quy tắc tối đa {WritingStyleRules.MaxFieldLength:N0} ký tự.");
    public static readonly Error BriefTooLong = new("WritingStyle.BriefTooLong", $"Mô tả giọng văn tối đa {WritingStyleRules.MaxBriefLength:N0} ký tự.");
    public static readonly Error NoSamples = new("WritingStyle.NoSamples", "Hãy tick ít nhất một bài mẫu để phân tích.");
    public static readonly Error UrlInvalid = new("WritingStyle.UrlInvalid", "Link không hợp lệ. Link cần có dạng https://…");
    public static readonly Error ArticleNotFound = new("WritingStyle.ArticleNotFound", "Không tìm thấy phần bài viết trong trang. Hãy mở trang, sao chép bài rồi dán vào.");
    public static readonly Error FileUnsupported = new("WritingStyle.FileUnsupported", "Chỉ nhận tệp .txt, .md, .html hoặc .docx.");
    public static readonly Error FileTooLarge = new("WritingStyle.FileTooLarge", "Tệp lớn hơn 20 MB.");
    public static readonly Error FileNotUtf8 = new("WritingStyle.FileNotUtf8", "Tệp không phải UTF-8. Hãy lưu lại với mã hóa UTF-8 rồi thử lại.");
    public static readonly Error FileCorrupt = new("WritingStyle.FileCorrupt", "Không đọc được tệp Word này. Tệp có thể bị hỏng hoặc đặt mật khẩu.");

    public static Error FileUnreadable(string reason) => new("WritingStyle.FileUnreadable", $"Không đọc được tệp: {reason}");

    public static Error Ai(string message) => new("WritingStyle.Ai", message);
}
