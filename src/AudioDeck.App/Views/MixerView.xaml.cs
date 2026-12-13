using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioDeck.App.Services;
using AudioDeck.App.ViewModels;

namespace AudioDeck.App.Views;

public partial class MixerView : UserControl
{
    public MixerView() => InitializeComponent();

    /// <summary>Shift + wheel scrolls the channel list (wheel alone adjusts volume on a channel).</summary>
    private void OnScrollerPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0 || sender is not ScrollViewer scroller)
        {
            return;
        }

        if (scroller.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled)
        {
            scroller.ScrollToVerticalOffset(scroller.VerticalOffset - e.Delta);
        }
        else
        {
            scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta);
        }

        e.Handled = true;
    }

    /// <summary>Live reorder: the dragged channel takes the place of the one under the cursor.</summary>
    private void OnChannelDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        if (e.Data.GetData(ChannelDrag.DataFormat) is string sourceKey &&
            ChannelDrag.ChannelAt(e.OriginalSource) is { } target &&
            DataContext is MixerViewModel mixer)
        {
            e.Effects = DragDropEffects.Move;
            if (target.Key.Value != sourceKey)
            {
                mixer.MoveChannel(sourceKey, target.Key.Value);
            }
        }

        e.Handled = true;
    }

    private void OnChannelDrop(object sender, DragEventArgs e) => e.Handled = true;
}
