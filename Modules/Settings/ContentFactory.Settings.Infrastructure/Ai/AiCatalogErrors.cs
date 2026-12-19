using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Infrastructure.Ai;

internal static class AiCatalogErrors
{
    public static Error Unauthorized(int status) =>
        new("AiSettings.Unauthorized", $"API key không hợp lệ hoặc không có quyền (HTTP {status}).");

    public static Error RateLimited => new("AiSettings.RateLimited", "Bị giới hạn tốc độ hoặc hết quota (HTTP 429).");

    public static Error Http(int status, string body) => new("AiSettings.HttpError", $"Lỗi HTTP {status}: {body}");

    public static Error ConnectionFailed(string reason) => new("AiSettings.ConnectionFailed", $"Không kết nối được: {reason}");

    public static Error BadResponse => new("AiSettings.BadResponse", "Phản hồi không đúng định dạng danh sách model. Kiểm tra lại Base URL.");
}
