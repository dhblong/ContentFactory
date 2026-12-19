using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using ContentFactory.Campaigns.Application.Contracts;

namespace ContentFactory.Shell.Wpf.ViewModels;

/// <summary>Status badge colours. Parameter "Back" gives the 15% tint, anything else the text colour.</summary>
public sealed class StateBrushConverter : IValueConverter
{
    private static readonly Dictionary<CampaignState, (SolidColorBrush Fore, SolidColorBrush Back)> Brushes = new()
    {
        [CampaignState.Draft] = Pair(0x6B, 0x72, 0x80),
        [CampaignState.Ready] = Pair(0x25, 0x63, 0xEB),
        [CampaignState.Running] = Pair(0x16, 0xA3, 0x4A),
        [CampaignState.Paused] = Pair(0xD9, 0x77, 0x06),
        [CampaignState.Completed] = Pair(0x0D, 0x94, 0x88),
        [CampaignState.Cancelled] = Pair(0xDC, 0x26, 0x26),
    };

    // A new campaign has no state yet; it is shown like a draft.
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var pair = Brushes[value as CampaignState? ?? CampaignState.Draft];
        return parameter as string == "Back" ? pair.Back : pair.Fore;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static (SolidColorBrush, SolidColorBrush) Pair(byte r, byte g, byte b) =>
        (Frozen(Color.FromRgb(r, g, b)), Frozen(Color.FromArgb(0x26, r, g, b)));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>Topics × variants = posts the campaign will generate.</summary>
public sealed class TotalPostsConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values is [int topics, int variants] ? (topics * variants).ToString("N0", culture) : string.Empty;

    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
