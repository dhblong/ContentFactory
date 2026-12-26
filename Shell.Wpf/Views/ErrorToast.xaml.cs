using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;

namespace ContentFactory.Shell.Wpf.Views;

public partial class ErrorToast : UserControl
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(ErrorToast), new PropertyMetadata(null));

    public ErrorToast()
    {
        InitializeComponent();
    }

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    // SetCurrentValue giữ nguyên binding, nên lỗi sau vẫn hiện.
    private void OnClose(object sender, RoutedEventArgs e) => SetCurrentValue(MessageProperty, null);

    private void OnToastUpdated(object? sender, DataTransferEventArgs e)
    {
        if (Message is not null)
        {
            UIElementAutomationPeer.CreatePeerForElement(ToastText).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
