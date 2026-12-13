using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.App.Services;

/// <summary>
/// Extracts real application icons (from the executable or the session's icon path) at 64 px
/// on a background thread, with an in-memory cache. Returns null when no icon is available;
/// the UI then shows a monogram tile.
/// </summary>
public static class IconService
{
    private const int IconSize = 64;
    private static readonly ConcurrentDictionary<string, Task<ImageSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static Task<ImageSource?> GetAsync(string? executablePath, string? sessionIconPath)
    {
        var (file, index) = ParseIconLocation(sessionIconPath) ?? (executablePath ?? string.Empty, 0);
        if (string.IsNullOrWhiteSpace(file))
        {
            return Task.FromResult<ImageSource?>(null);
        }

        var key = $"{file}|{index}";
        return Cache.GetOrAdd(key, _ => Task.Run(() => Extract(file, index)));
    }

    /// <summary>Parses "@%SystemRoot%\System32\AudioSrv.dll,-203" or "C:\x\app.exe,0".</summary>
    internal static (string File, int Index)? ParseIconLocation(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return null;
        }

        var s = Environment.ExpandEnvironmentVariables(location.Trim().TrimStart('@').Trim('"'));
        var comma = s.LastIndexOf(',');
        if (comma > 0 && int.TryParse(s[(comma + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
        {
            return (s[..comma], index);
        }

        return (s, 0);
    }

    private static ImageSource? Extract(string file, int index)
    {
        IntPtr large = IntPtr.Zero;
        IntPtr small = IntPtr.Zero;
        try
        {
            var size = (uint)(IconSize | (16 << 16)); // LOWORD = large size, HIWORD = small size
            var hr = SHDefExtractIcon(file, index, 0, out large, out small, size);
            if (hr != 0 || large == IntPtr.Zero)
            {
                return null;
            }

            // Copy the interop bitmap into a plain, frozen BitmapSource so it can cross to the UI thread
            // and no longer depends on the HICON.
            var interop = Imaging.CreateBitmapSourceFromHIcon(large, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(IconSize, IconSize));
            var stride = interop.PixelWidth * ((interop.Format.BitsPerPixel + 7) / 8);
            var pixels = new byte[stride * interop.PixelHeight];
            interop.CopyPixels(pixels, stride, 0);
            var bitmap = BitmapSource.Create(interop.PixelWidth, interop.PixelHeight, 96, 96, interop.Format, null, pixels, stride);
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException)
        {
            Log.Warn($"Icon extraction failed for {System.IO.Path.GetFileName(file)}: {ex.Message}");
            return null;
        }
        finally
        {
            if (large != IntPtr.Zero)
            {
                DestroyIcon(large);
            }

            if (small != IntPtr.Zero)
            {
                DestroyIcon(small);
            }
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHDefExtractIconW")]
    private static extern int SHDefExtractIcon(string iconFile, int iconIndex, uint flags, out IntPtr largeIcon, out IntPtr smallIcon, uint iconSize);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
