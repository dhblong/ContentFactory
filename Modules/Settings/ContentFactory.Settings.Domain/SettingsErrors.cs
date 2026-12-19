using ContentFactory.BuildingBlocks.Results;

namespace ContentFactory.Settings.Domain;

public static class SettingsErrors
{
    public static readonly Error ServerRequired = new("Settings.ServerRequired", "Máy chủ là bắt buộc.");

    public static readonly Error PortOutOfRange = new("Settings.PortOutOfRange", $"Cổng phải từ {DatabaseSettings.MinPort} đến {DatabaseSettings.MaxPort}.");

    public static readonly Error DatabaseRequired = new("Settings.DatabaseRequired", "Tên database là bắt buộc.");

    public static readonly Error UserNameRequired = new("Settings.UserNameRequired", "Tài khoản là bắt buộc.");

    public static Error InvalidCharacters(string key) =>
        new("Settings.InvalidCharacters", $"Giá trị của {key} chứa ký tự không lưu được vào XML.");

    public static Error WriteFailed(string reason) =>
        new("Settings.WriteFailed", $"Không ghi được config.xml: {reason}");
}
