using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>
/// Saves and restores window position through Win32 Get/SetWindowPlacement. Unlike WPF's
/// Left/Top (DIPs relative to the primary monitor's DPI), this keeps the window on the same
/// monitor at the right size in mixed-DPI setups, and Windows itself pulls the window back
/// on-screen if that monitor has been disconnected.
/// </summary>
public static class NativeWindowPlacement
{
    private const int SW_SHOWNORMAL = 1;
    private const int SW_SHOWMAXIMIZED = 3;

    public static NativePlacement? Capture(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return null;
        }

        var wp = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(hwnd, ref wp))
        {
            return null;
        }

        var placement = new NativePlacement
        {
            Left = wp.normalPosition.Left,
            Top = wp.normalPosition.Top,
            Right = wp.normalPosition.Right,
            Bottom = wp.normalPosition.Bottom,
            Maximized = wp.showCmd == SW_SHOWMAXIMIZED,
        };
        return placement.IsValid ? placement : null;
    }

    /// <summary>Call from SourceInitialized (HWND exists, window not shown yet).</summary>
    public static bool Restore(Window window, NativePlacement? placement)
    {
        if (placement is not { IsValid: true })
        {
            return false;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        var wp = new WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<WINDOWPLACEMENT>(),
            flags = 0,
            // Never restore minimized: the user would not see the app start.
            showCmd = placement.Maximized ? SW_SHOWMAXIMIZED : SW_SHOWNORMAL,
            normalPosition = new RECT { Left = placement.Left, Top = placement.Top, Right = placement.Right, Bottom = placement.Bottom },
        };
        return SetWindowPlacement(hwnd, ref wp);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public POINT minPosition;
        public POINT maxPosition;
        public RECT normalPosition;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT placement);
}
