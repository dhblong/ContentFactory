using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.PromptEngine.Domain;

public static class PromptEngineErrors
{
    public static readonly Error RecipeNotFound = new("PromptEngine.RecipeNotFound", "Không tìm thấy công thức prompt cho loại nội dung này.");
    public static readonly Error MissingBlock = new("PromptEngine.MissingBlock", "Mẫu prompt thiếu một phần bắt buộc.");
    public static readonly Error InvalidVariantCount = new("PromptEngine.InvalidVariantCount", "Số biến thể phải nằm trong khoảng 1 đến 20.");

    public static Error InvalidTemplate(string message) => new("PromptEngine.InvalidTemplate", message);
}
