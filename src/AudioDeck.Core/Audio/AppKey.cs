namespace AudioDeck.Core.Audio;

/// <summary>
/// Stable identity of an application across launches. Based on the normalized executable
/// file name (e.g. "discord.exe"), never on the process id, so profiles, pins and macros
/// keep working after the app restarts or updates to a new install folder.
/// </summary>
public readonly record struct AppKey
{
    /// <summary>Key used for the Windows "System sounds" session.</summary>
    public static readonly AppKey SystemSounds = new("@system-sounds");

    /// <summary>Key used when the owning executable could not be determined.</summary>
    public static readonly AppKey Unknown = new("@unknown");

    public string Value { get; }

    public AppKey(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value.Trim().ToLowerInvariant();
    }

    public bool IsSpecial => Value.StartsWith('@');

    public override string ToString() => Value;
}
