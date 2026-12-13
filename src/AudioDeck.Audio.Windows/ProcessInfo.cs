using System.Diagnostics;
using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;

namespace AudioDeck.Audio.Windows;

/// <summary>
/// Process queries that work without administrator rights (PROCESS_QUERY_LIMITED_INFORMATION).
/// Never reads process memory and never touches the target beyond this documented query,
/// so it is safe next to anti-cheat systems.
/// </summary>
internal static class ProcessInfo
{
    private static readonly Dictionary<string, (string? Description, string? Product)> VersionCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static string? TryGetImagePath(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }

        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[1024];
        var size = buffer.Length;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size)
            ? new string(buffer, 0, size)
            : null;
    }

    /// <summary>
    /// False only when the process definitely no longer exists. Access-denied (protected
    /// processes, some games) is treated as "running" so we never hide a live session.
    /// </summary>
    public static bool IsRunning(int pid)
    {
        if (pid <= 0)
        {
            return true;
        }

        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            return Marshal.GetLastPInvokeError() != NativeMethods.ERROR_INVALID_PARAMETER;
        }

        return !NativeMethods.GetExitCodeProcess(handle, out var code) || code == NativeMethods.STILL_ACTIVE;
    }

    /// <summary>File description and product name from the executable's version resource (cached).</summary>
    public static (string? Description, string? Product) GetVersionStrings(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return (null, null);
        }

        lock (VersionCache)
        {
            if (VersionCache.TryGetValue(path, out var cached))
            {
                return cached;
            }
        }

        (string?, string?) result;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            result = (info.FileDescription, info.ProductName);
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            result = (null, null);
        }

        lock (VersionCache)
        {
            VersionCache[path] = result;
        }

        return result;
    }

    public static string? ResolveIndirectString(string? value)
    {
        if (string.IsNullOrEmpty(value) || !value.StartsWith('@'))
        {
            return value;
        }

        var buffer = new char[512];
        return NativeMethods.SHLoadIndirectString(value, buffer, (uint)buffer.Length, IntPtr.Zero) == HResult.S_OK
            ? new string(buffer, 0, Array.IndexOf(buffer, '\0') is var n and >= 0 ? n : buffer.Length)
            : null;
    }
}
