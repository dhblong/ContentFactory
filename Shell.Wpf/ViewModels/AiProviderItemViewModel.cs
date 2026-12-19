using System.Collections.ObjectModel;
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

    [ObservableProperty]
    public partial bool ShowApiKey { get; set; }

    public bool ShowsBaseUrl => Kind == AiProviderKind.OpenAICompatible;

    /// <summary>Models returned by the last successful test.</summary>
    public ObservableCollection<string> ModelSuggestions { get; } = [];

    public AiProviderDto ToDto() => new(Name, Kind, ApiKey, Model, BaseUrl, Enabled, IsDefault);
}
