using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Domain;

public static class AiSettingsErrors
{
    public static readonly Error NameRequired = new("AiSettings.NameRequired", "Tên cấu hình AI là bắt buộc.");

    public static readonly Error DefaultRequired = new("AiSettings.DefaultRequired", "Hãy chọn một cấu hình AI đang bật làm mặc định.");

    public static readonly Error MultipleDefaults = new("AiSettings.MultipleDefaults", "Chỉ được có một cấu hình AI mặc định.");

    public static Error NameTooLong(string name) =>
        new("AiSettings.NameTooLong", $"Tên \"{Short(name)}\" dài quá {AiProvider.MaxNameLength} ký tự.");

    public static Error ApiKeyRequired(string name) => new("AiSettings.ApiKeyRequired", $"\"{name}\": API key là bắt buộc.");

    public static Error ModelRequired(string name) => new("AiSettings.ModelRequired", $"\"{name}\": Model là bắt buộc.");

    public static Error ModelTooLong(string name) =>
        new("AiSettings.ModelTooLong", $"\"{name}\": Model dài quá {AiProvider.MaxModelLength} ký tự.");

    public static Error BaseUrlInvalid(string name) =>
        new("AiSettings.BaseUrlInvalid", $"\"{name}\": Base URL phải là địa chỉ http:// hoặc https:// đầy đủ.");

    public static Error DisabledDefault(string name) =>
        new("AiSettings.DisabledDefault", $"\"{name}\" đang tắt nên không thể là mặc định.");

    public static Error DuplicateName(string name) => new("AiSettings.DuplicateName", $"Tên \"{name}\" bị trùng.");

    public static Error PriceInvalid(string name) =>
        new("AiSettings.PriceInvalid", $"\"{name}\": Giá token phải là số từ 0 trở lên, ví dụ 0,5.");

    public static Error PriceIncomplete(string name) =>
        new("AiSettings.PriceIncomplete", $"\"{name}\": Hãy nhập cả giá đầu vào và giá đầu ra, hoặc để trống cả hai.");

    private static string Short(string name) => name.Length <= 30 ? name : name[..30] + "…";
}
