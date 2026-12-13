namespace AudioDeck.Core.Settings;

/// <summary>Rectangle in device-independent pixels (WPF units).</summary>
public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;

    public double Bottom => Top + Height;

    public double IntersectionArea(ScreenRect other)
    {
        var w = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        var h = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        return w > 0 && h > 0 ? w * h : 0;
    }
}

/// <summary>Window rectangle in device-independent pixels, used for first-run sizing.</summary>
public sealed class WindowPlacement
{
    public double Left { get; set; }

    public double Top { get; set; }

    public double Width { get; set; }

    public double Height { get; set; }

    public bool IsMaximized { get; set; }
}

/// <summary>
/// Makes sure a remembered window position is still usable: the monitor may have been
/// unplugged, resolution or DPI may have changed since the last session.
/// </summary>
public static class PlacementValidator
{
    /// <summary>Minimum visible size (in both axes) for a saved position to be accepted as-is.</summary>
    public const double MinVisible = 120;

    /// <param name="saved">Saved placement, may be null on first run.</param>
    /// <param name="workAreas">Work areas of all monitors; the first one must be the primary monitor.</param>
    /// <param name="defaultWidth">Width used on first run.</param>
    /// <param name="defaultHeight">Height used on first run.</param>
    /// <param name="minWidth">Window minimum width.</param>
    /// <param name="minHeight">Window minimum height.</param>
    public static WindowPlacement Validate(
        WindowPlacement? saved,
        IReadOnlyList<ScreenRect> workAreas,
        double defaultWidth,
        double defaultHeight,
        double minWidth,
        double minHeight)
    {
        if (workAreas.Count == 0)
        {
            return new WindowPlacement { Left = 0, Top = 0, Width = defaultWidth, Height = defaultHeight };
        }

        var primary = workAreas[0];

        if (saved is not null &&
            double.IsFinite(saved.Left) && double.IsFinite(saved.Top) &&
            double.IsFinite(saved.Width) && double.IsFinite(saved.Height) &&
            saved.Width >= minWidth && saved.Height >= minHeight)
        {
            var rect = new ScreenRect(saved.Left, saved.Top, saved.Width, saved.Height);
            var host = workAreas.MaxBy(rect.IntersectionArea);
            var visibleW = Math.Min(rect.Right, host.Right) - Math.Max(rect.Left, host.Left);
            var visibleH = Math.Min(rect.Bottom, host.Bottom) - Math.Max(rect.Top, host.Top);

            if (visibleW >= Math.Min(MinVisible, rect.Width) && visibleH >= Math.Min(MinVisible, rect.Height))
            {
                // Still shrink to the monitor if the window became larger than it (resolution change).
                var width = Math.Min(saved.Width, host.Width);
                var height = Math.Min(saved.Height, host.Height);
                var left = ClampSafe(saved.Left, host.Left - width + MinVisible, host.Right - MinVisible);
                var top = ClampSafe(saved.Top, host.Top, host.Bottom - MinVisible);
                return new WindowPlacement
                {
                    Left = left,
                    Top = top,
                    Width = width,
                    Height = height,
                    IsMaximized = saved.IsMaximized,
                };
            }
        }

        var w = Math.Min(defaultWidth, primary.Width);
        var h = Math.Min(defaultHeight, primary.Height);
        return new WindowPlacement
        {
            Left = primary.Left + ((primary.Width - w) / 2),
            Top = primary.Top + ((primary.Height - h) / 2),
            Width = w,
            Height = h,
            IsMaximized = saved?.IsMaximized ?? false,
        };
    }

    private static double ClampSafe(double value, double min, double max) =>
        min > max ? min : Math.Clamp(value, min, max);
}
