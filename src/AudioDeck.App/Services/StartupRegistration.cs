using System.IO;
using AudioDeck.Core.Diagnostics;
using Microsoft.Win32;

namespace AudioDeck.App.Services;

/// <summary>"Start with Windows" through the per-user Run key (no admin rights, no scheduled tasks).</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "AudioDeck";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            if (enabled && Environment.ProcessPath is { } exe)
            {
                // Installed builds run from %LocalAppData%\AudioDeckApp\current\, which survives updates.
                key.SetValue(ValueName, $"\"{exe}\" --minimized");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Warn($"Could not update the startup entry: {ex.Message}");
        }
    }
}
