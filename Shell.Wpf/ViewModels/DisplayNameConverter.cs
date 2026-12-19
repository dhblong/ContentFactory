using System.Globalization;
using System.Windows.Data;
using ContentFactory.Campaigns.Application.Contracts;
using ContentFactory.Settings.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

public sealed class DisplayNameConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        CampaignContentType type => DisplayNames.Of(type),
        CampaignState state => DisplayNames.Of(state),
        AiProviderKind kind => DisplayNames.Of(kind),
        _ => value,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
