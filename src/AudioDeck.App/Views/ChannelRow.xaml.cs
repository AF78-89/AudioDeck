using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioDeck.App.Services;

namespace AudioDeck.App.Views;

public partial class ChannelRow : UserControl
{
    /// <summary>Width of the icon + name column; the Mini Mixer uses a narrower value.</summary>
    public static readonly DependencyProperty NameWidthProperty = DependencyProperty.Register(
        nameof(NameWidth), typeof(double), typeof(ChannelRow),
        new PropertyMetadata(190d, (d, e) => ((ChannelRow)d).NameColumn.Width = new GridLength((double)e.NewValue)));

    public ChannelRow()
    {
        InitializeComponent();
        ChannelDrag.EnableOn(DragHandle);
        ChannelMenus.Attach(Card);
    }

    public double NameWidth
    {
        get => (double)GetValue(NameWidthProperty);
        set => SetValue(NameWidthProperty, value);
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e) => WheelVolume.Handle(DataContext, e);

    private void OnMenuClick(object sender, RoutedEventArgs e) => ChannelMenus.OpenFrom((FrameworkElement)sender, Card);
}
