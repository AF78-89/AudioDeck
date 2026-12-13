using System.Windows;
using System.Windows.Media;

namespace AudioDeck.App.Controls;

/// <summary>
/// Segmented vertical level meter with peak-hold marker. Drawn directly in OnRender
/// (no visual tree per segment), so updating many meters at 30–60 Hz stays cheap.
/// Level/Peak are 0..1 positions on the log scale produced by VolumeMath.AmplitudeToMeter.
/// </summary>
public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PeakProperty = DependencyProperty.Register(
        nameof(Peak), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ActiveBrushProperty = DependencyProperty.Register(
        nameof(ActiveBrush), typeof(Brush), typeof(LevelMeter),
        new FrameworkPropertyMetadata(Brushes.SlateBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(System.Windows.Controls.Orientation), typeof(LevelMeter),
        new FrameworkPropertyMetadata(System.Windows.Controls.Orientation.Vertical, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsDimmedProperty = DependencyProperty.Register(
        nameof(IsDimmed), typeof(bool), typeof(LevelMeter),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush OffBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x24, 0x28, 0x33)));
    private static readonly Brush HotBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xB8, 0x3D)));
    private static readonly Brush ClipBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x66)));
    private static readonly Brush PeakBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEC, 0xEE, 0xF4)));

    /// <summary>Meter positions above which segments turn amber / red (≈ -12 dBFS / -3 dBFS).</summary>
    private const double HotThreshold = 0.8;
    private const double ClipThreshold = 0.95;
    private const double SegmentHeight = 3;
    private const double SegmentGap = 2;

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public double Peak
    {
        get => (double)GetValue(PeakProperty);
        set => SetValue(PeakProperty, value);
    }

    public Brush ActiveBrush
    {
        get => (Brush)GetValue(ActiveBrushProperty);
        set => SetValue(ActiveBrushProperty, value);
    }

    /// <summary>Vertical: fills bottom → top (fader strips). Horizontal: fills left → right (compact rows).</summary>
    public System.Windows.Controls.Orientation Orientation
    {
        get => (System.Windows.Controls.Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public bool IsDimmed
    {
        get => (bool)GetValue(IsDimmedProperty);
        set => SetValue(IsDimmedProperty, value);
    }

    public LevelMeter()
    {
        SnapsToDevicePixels = true;
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var horizontal = Orientation == System.Windows.Controls.Orientation.Horizontal;
        var length = horizontal ? ActualWidth : ActualHeight;
        var thickness = horizontal ? ActualHeight : ActualWidth;
        if (thickness <= 0 || length <= SegmentHeight)
        {
            return;
        }

        var pitch = SegmentHeight + SegmentGap;
        var count = (int)((length + SegmentGap) / pitch);
        if (count <= 0)
        {
            return;
        }

        var lit = (int)Math.Round(Math.Clamp(Level, 0, 1) * count);
        var peakIndex = (int)Math.Round(Math.Clamp(Peak, 0, 1) * count) - 1;
        var radius = Math.Min(1.0, thickness / 2);

        if (IsDimmed)
        {
            dc.PushOpacity(0.35);
        }

        for (var i = 0; i < count; i++)
        {
            var position = (i + 1) / (double)count;
            Brush brush;
            if (i < lit)
            {
                brush = position > ClipThreshold ? ClipBrush : position > HotThreshold ? HotBrush : ActiveBrush;
            }
            else if (i == peakIndex && Peak > 0.02)
            {
                brush = PeakBrush;
            }
            else
            {
                brush = OffBrush;
            }

            var rect = horizontal
                ? new Rect(i * pitch, 0, SegmentHeight, thickness)
                : new Rect(0, length - ((i + 1) * pitch) + SegmentGap, thickness, SegmentHeight);
            dc.DrawRoundedRectangle(brush, null, rect, radius, radius);
        }

        if (IsDimmed)
        {
            dc.Pop();
        }
    }

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
