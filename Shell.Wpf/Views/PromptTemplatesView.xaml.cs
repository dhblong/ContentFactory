using System.Windows;
using System.Windows.Controls;
using ContentFactory.PromptEngine.Application;
using ContentFactory.Shell.Wpf.ViewModels;

namespace ContentFactory.Shell.Wpf.Views;

public partial class PromptTemplatesView : UserControl
{
    public PromptTemplatesView()
    {
        InitializeComponent();
    }

    /// <summary>Người dùng chọn ở lại phần đang sửa: danh sách bỏ qua lựa chọn cũ khi còn đang xử lý cú bấm, nên đặt lại sau đó.</summary>
    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (DataContext is PromptTemplatesViewModel vm)
        {
            KindList.SelectedIndex = KindList.Items.IndexOf(vm.SelectedKind);
            PartList.SelectedIndex = PartList.Items.IndexOf(vm.SelectedPart);
        }
    });

    /// <summary>Chèn biến vào chỗ con trỏ, thay phần đang bôi đen.</summary>
    private void OnInsert(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PromptVariable variable } && !Editor.IsReadOnly)
        {
            Editor.SelectedText = variable.Snippet.ReplaceLineEndings();
            Editor.CaretIndex = Editor.SelectionStart + Editor.SelectionLength;
            Editor.Focus();
        }
    }
}
