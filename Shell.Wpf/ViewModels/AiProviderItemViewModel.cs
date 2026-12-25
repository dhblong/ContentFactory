using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed partial class AiProviderItemViewModel : ObservableObject
{
    public AiProviderItemViewModel(AiProviderDto dto)
    {
        Name = dto.Name;
        Kind = dto.Kind;
        ApiKey = dto.ApiKey;
        Model = dto.Model;
        BaseUrl = dto.BaseUrl;
        Enabled = dto.Enabled;
        IsDefault = dto.IsDefault;
        InputPrice = Text(dto.InputPrice);
        OutputPrice = Text(dto.OutputPrice);
    }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsBaseUrl))]
    public partial AiProviderKind Kind { get; set; }

    [ObservableProperty]
    public partial string ApiKey { get; set; }

    [ObservableProperty]
    public partial string Model { get; set; }

    [ObservableProperty]
    public partial string BaseUrl { get; set; }

    [ObservableProperty]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    public partial bool IsDefault { get; set; }

    /// <summary>USD mỗi 1 triệu token, nhận cả dấu phẩy và dấu chấm thập phân.</summary>
    [ObservableProperty]
    public partial string InputPrice { get; set; }

    [ObservableProperty]
    public partial string OutputPrice { get; set; }

    [ObservableProperty]
    public partial bool ShowApiKey { get; set; }

    public bool ShowsBaseUrl => Kind == AiProviderKind.OpenAICompatible;

    /// <summary>Models returned by the last successful test.</summary>
    public ObservableCollection<string> ModelSuggestions { get; } = [];

    public AiProviderDto ToDto() => new(Name, Kind, ApiKey, Model, BaseUrl, Enabled, IsDefault, Price(InputPrice), Price(OutputPrice));

    // Chữ không đọc được thành giá âm để dịch vụ báo lỗi thay vì lặng lẽ bỏ giá.
    private static decimal? Price(string text) =>
        string.IsNullOrWhiteSpace(text) ? null
        : decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var price) ? price
        : -1;

    private static string Text(decimal? price) => price?.ToString("0.######", KeywordRowViewModel.Vietnamese) ?? string.Empty;
}
