using System.Windows;
using System.Windows.Media;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>Applies the user's accent colour by replacing the Accent.* resources at runtime.</summary>
public static class ThemeService
{
    public static void ApplyAccent(string hex)
    {
        Color accent;
        try
        {
            accent = (Color)ColorConverter.ConvertFromString(hex);
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
            accent = (Color)ColorConverter.ConvertFromString(AppSettings.DefaultAccent);
        }

        var res = Application.Current.Resources;
        res["Accent.Color"] = accent;
        res["Accent.Brush"] = Frozen(new SolidColorBrush(accent));
        res["Accent.Hover.Brush"] = Frozen(new SolidColorBrush(Lighten(accent, 0.15)));
        res["Accent.Soft.Brush"] = Frozen(new SolidColorBrush(WithAlpha(accent, 0x29)));
        res["Accent.Faint.Brush"] = Frozen(new SolidColorBrush(WithAlpha(accent, 0x12)));

        var fill = new LinearGradientBrush { StartPoint = new Point(0, 1), EndPoint = new Point(0, 0) };
        fill.GradientStops.Add(new GradientStop(Darken(accent, 0.25), 0));
        fill.GradientStops.Add(new GradientStop(accent, 1));
        res["Accent.Fill.Brush"] = Frozen(fill);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static Color Lighten(Color c, double amount) => Color.FromRgb(
        (byte)(c.R + ((255 - c.R) * amount)),
        (byte)(c.G + ((255 - c.G) * amount)),
        (byte)(c.B + ((255 - c.B) * amount)));

    private static Color Darken(Color c, double amount) => Color.FromRgb(
        (byte)(c.R * (1 - amount)),
        (byte)(c.G * (1 - amount)),
        (byte)(c.B * (1 - amount)));
}
