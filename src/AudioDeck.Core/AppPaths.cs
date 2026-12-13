namespace AudioDeck.Core;

/// <summary>
/// Where AudioDeck keeps its data. Nothing is ever written next to the executable, because
/// the Steam install folder is replaced on update and may be read-only.
/// Set AUDIODECK_DATA_DIR to redirect everything (portable mode, tests, support).
/// </summary>
public static class AppPaths
{
    public const string ProductFolder = "AudioDeck";

    /// <summary>Roaming data: settings, profiles, macros.</summary>
    public static string DataDirectory =>
        Override ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductFolder);

    /// <summary>Machine-local data: logs and caches.</summary>
    public static string LocalDirectory =>
        Override ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductFolder);

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string LogDirectory => Path.Combine(LocalDirectory, "logs");

    private static string? Override =>
        Environment.GetEnvironmentVariable("AUDIODECK_DATA_DIR") is { Length: > 0 } dir ? dir : null;
}
