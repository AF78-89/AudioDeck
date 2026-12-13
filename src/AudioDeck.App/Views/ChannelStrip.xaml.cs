using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioDeck.App.Services;
using AudioDeck.App.ViewModels;

namespace AudioDeck.App.Views;

public partial class ChannelStrip : UserControl
{
    public ChannelStrip()
    {
        InitializeComponent();
        ChannelDrag.EnableOn(DragHandle);
        ChannelMenus.Attach(Card);
    }

    /// <summary>Mouse wheel over a strip adjusts its volume: 2% per notch, 1% with Ctrl. Shift+wheel scrolls the mixer.</summary>
    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e) => WheelVolume.Handle(DataContext, e);

    private void OnMenuClick(object sender, RoutedEventArgs e) => ChannelMenus.OpenFrom((FrameworkElement)sender, Card);
}

/// <summary>Shared mouse-wheel volume behaviour for strips and rows.</summary>
internal static class WheelVolume
{
    public static void Handle(object? dataContext, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 || dataContext is not ChannelViewModelBase { IsOnline: true } vm)
        {
            return;
        }

        var step = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? 1 : 2;
        vm.Volume = Math.Round(vm.Volume) + (e.Delta > 0 ? step : -step);
        e.Handled = true;
    }
}
