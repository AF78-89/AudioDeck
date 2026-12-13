using System.Windows;
using System.Windows.Input;
using AudioDeck.App.ViewModels;

namespace AudioDeck.App.Services;

/// <summary>
/// Drag-and-drop reordering of channels. A strip/row registers its drag handle (icon + name area)
/// with <see cref="EnableOn"/>; the mixer view handles DragOver and moves channels live.
/// Faders and buttons are never drag handles, so dragging never fights with volume changes.
/// </summary>
public static class ChannelDrag
{
    public const string DataFormat = "AudioDeck.ChannelKey";

    private static Point _start;
    private static bool _armed;

    public static void EnableOn(FrameworkElement handle)
    {
        handle.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _start = e.GetPosition(null);
            _armed = handle.DataContext is AppChannelViewModel;
        };
        handle.PreviewMouseLeftButtonUp += (_, _) => _armed = false;
        handle.PreviewMouseMove += (_, e) => OnMove(handle, e);
    }

    private static void OnMove(FrameworkElement handle, MouseEventArgs e)
    {
        if (!_armed || e.LeftButton != MouseButtonState.Pressed || handle.DataContext is not AppChannelViewModel vm)
        {
            return;
        }

        var delta = e.GetPosition(null) - _start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _armed = false;
        vm.IsDragging = true;
        try
        {
            DragDrop.DoDragDrop(handle, new DataObject(DataFormat, vm.Key.Value), DragDropEffects.Move);
        }
        finally
        {
            vm.IsDragging = false;
        }
    }

    /// <summary>Resolves the channel under the cursor during DragOver.</summary>
    public static AppChannelViewModel? ChannelAt(object? originalSource) => originalSource switch
    {
        FrameworkElement fe => fe.DataContext as AppChannelViewModel,
        FrameworkContentElement fce => fce.DataContext as AppChannelViewModel,
        _ => null,
    };
}
