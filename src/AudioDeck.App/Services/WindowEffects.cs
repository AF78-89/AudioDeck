using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace AudioDeck.App.Services;

/// <summary>
/// Documented DWM attributes for a native-feeling frameless window. Each call is best-effort:
/// on Windows 10 the Windows 11-only attributes simply return an error and are ignored.
/// </summary>
public static class WindowEffects
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20; // Windows 10 20H1+ / Windows 11
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33; // Windows 11
    private const int DWMWA_BORDER_COLOR = 34; // Windows 11
    private const int DWMWCP_ROUND = 2;

    public static void Apply(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var dark = 1;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        var corner = DWMWCP_ROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        // COLORREF 0x00BBGGRR: graphite border matching Stroke.Color (#22262F).
        var border = 0x002F2622;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
