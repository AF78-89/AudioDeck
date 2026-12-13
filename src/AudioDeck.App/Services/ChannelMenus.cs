using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using AudioDeck.App.ViewModels;

namespace AudioDeck.App.Services;

/// <summary>
/// Channel options menu (pin, move, reset, hide). Opened from the "⋯" button or by right-clicking
/// a strip/row. Only application channels get a menu; the master channel has none.
/// </summary>
public static class ChannelMenus
{
    /// <summary>Gives <paramref name="card"/> a right-click menu whenever its DataContext is an app channel.</summary>
    public static void Attach(FrameworkElement card)
    {
        void Refresh()
        {
            if (card.DataContext is AppChannelViewModel)
            {
                var menu = card.ContextMenu ?? (ContextMenu)card.FindResource("ChannelMenu");
                menu.DataContext = card.DataContext;
                card.ContextMenu = menu;
            }
            else
            {
                card.ContextMenu = null;
            }
        }

        card.DataContextChanged += (_, _) => Refresh();
        Refresh();
    }

    public static void OpenFrom(FrameworkElement button, FrameworkElement card)
    {
        if (card.ContextMenu is not { } menu)
        {
            return;
        }

        menu.DataContext = card.DataContext;
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }
}
