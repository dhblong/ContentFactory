using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.PromptEngine.Domain;

public static class PromptEngineErrors
{
    public static readonly Error BlockContentRequired = new("PromptEngine.BlockContentRequired", "Nội dung khối prompt không được để trống.");
    public static readonly Error BlockContentTypeRequired = new("PromptEngine.BlockContentTypeRequired", "Khối prompt phải áp dụng cho ít nhất một loại nội dung.");
    public static readonly Error RecipeNotFound = new("PromptEngine.RecipeNotFound", "Không tìm thấy công thức prompt cho loại nội dung này.");
    public static readonly Error MissingVariable = new("PromptEngine.MissingVariable", "Prompt thiếu biến bắt buộc.");
    public static readonly Error InvalidVariantCount = new("PromptEngine.InvalidVariantCount", "Số biến thể phải nằm trong khoảng 1 đến 20.");
}
