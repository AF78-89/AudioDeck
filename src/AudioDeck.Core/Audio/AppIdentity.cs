namespace AudioDeck.Core.Audio;

/// <summary>
/// Maps raw Windows audio-session data to a stable <see cref="AppKey"/> and a friendly name.
/// Pure functions: fully unit-tested.
/// </summary>
public static class AppIdentity
{
    /// <summary>
    /// Helper processes that should be grouped under their main application's channel.
    /// </summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["steamwebhelper.exe"] = "steam.exe",
        ["obs32.exe"] = "obs64.exe",
        ["spotifywebhelper.exe"] = "spotify.exe",
    };

    /// <summary>
    /// Curated names for apps whose version resources are unhelpful
    /// (e.g. Steam reports "Steam Client Bootstrapper").
    /// </summary>
    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["discord.exe"] = "Discord",
        ["discordptb.exe"] = "Discord PTB",
        ["discordcanary.exe"] = "Discord Canary",
        ["spotify.exe"] = "Spotify",
        ["chrome.exe"] = "Google Chrome",
        ["msedge.exe"] = "Microsoft Edge",
        ["firefox.exe"] = "Firefox",
        ["brave.exe"] = "Brave",
        ["opera.exe"] = "Opera",
        ["opera_gx.exe"] = "Opera GX",
        ["obs64.exe"] = "OBS Studio",
        ["steam.exe"] = "Steam",
        ["teamspeak.exe"] = "TeamSpeak",
        ["ts3client_win64.exe"] = "TeamSpeak 3",
        ["vlc.exe"] = "VLC",
        ["wavelink.exe"] = "Wave Link",
    };

    private static readonly HashSet<string> GenericDescriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "application", "app", "launcher", "bootstrapper", "client", "host",
    };

    /// <summary>Builds the key for an executable path or file name. Returns <see cref="AppKey.Unknown"/> when empty.</summary>
    public static AppKey FromExecutablePath(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return AppKey.Unknown;
        }

        // Works for both "C:\x\y.exe" and the NT form "\Device\HarddiskVolume3\x\y.exe".
        var trimmed = executablePath.Trim().TrimEnd('\\', '/');
        var slash = trimmed.LastIndexOfAny(['\\', '/']);
        var fileName = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
        if (fileName.Length == 0)
        {
            return AppKey.Unknown;
        }

        return new AppKey(Aliases.TryGetValue(fileName, out var alias) ? alias : fileName);
    }

    /// <summary>
    /// Extracts the executable path embedded in an audio-session identifier
    /// (IAudioSessionControl2::GetSessionIdentifier). Format observed on Windows 10/11:
    /// <c>{0.0.0.00000000}.{endpoint-guid}|\Device\HarddiskVolume3\Path\App.exe%b{guid}</c>.
    /// Used only as a fallback when the process cannot be opened. Format is not contractually
    /// documented, so callers must tolerate <c>null</c>.
    /// </summary>
    public static string? ExtractExecutablePath(string? sessionIdentifier)
    {
        if (string.IsNullOrEmpty(sessionIdentifier))
        {
            return null;
        }

        var bar = sessionIdentifier.IndexOf('|', StringComparison.Ordinal);
        if (bar < 0)
        {
            return null;
        }

        var end = sessionIdentifier.IndexOf("%b", bar + 1, StringComparison.Ordinal);
        var path = end > bar
            ? sessionIdentifier[(bar + 1)..end]
            : sessionIdentifier[(bar + 1)..];

        return path.Contains('\\', StringComparison.Ordinal) &&
               path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? path
            : null;
    }

    /// <summary>
    /// Chooses the best human-readable name. Order: curated name, session display name
    /// (skipping unresolved "@resource" strings), file description, product name, executable name.
    /// </summary>
    public static string ResolveDisplayName(
        AppKey key,
        string? sessionDisplayName,
        string? fileDescription,
        string? productName)
    {
        if (KnownNames.TryGetValue(key.Value, out var known))
        {
            return known;
        }

        if (IsUsable(sessionDisplayName))
        {
            return sessionDisplayName!.Trim();
        }

        if (IsUsable(fileDescription) && !GenericDescriptions.Contains(fileDescription!.Trim()))
        {
            return fileDescription.Trim();
        }

        if (IsUsable(productName))
        {
            return productName!.Trim();
        }

        if (key.IsSpecial)
        {
            return key == AppKey.SystemSounds ? "System sounds" : "Unknown app";
        }

        return Prettify(key.Value);
    }

    private static bool IsUsable(string? s) =>
        !string.IsNullOrWhiteSpace(s) && !s.TrimStart().StartsWith('@');

    private static string Prettify(string fileName)
    {
        var name = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? fileName[..^4]
            : fileName;
        name = name.Replace('_', ' ').Replace('-', ' ').Trim();
        return name.Length == 0
            ? fileName
            : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
