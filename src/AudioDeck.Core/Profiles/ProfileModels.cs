using AudioDeck.Core.Macros;

namespace AudioDeck.Core.Profiles;

/// <summary>
/// A saved audio configuration. Applied to running apps immediately and to apps that start
/// later (as soon as their audio session appears), until another profile is activated.
/// </summary>
public sealed class AudioProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Per-app or per-group rules (app key, <see cref="MacroTargets.Game"/>, <see cref="MacroTargets.Browser"/>).</summary>
    public List<ProfileRule> Rules { get; set; } = [];

    /// <summary>Volume for every app without a rule (null = leave them alone).</summary>
    public int? OthersVolume { get; set; }

    /// <summary>Activate automatically while any of these apps is running (app keys).</summary>
    public List<string> AutoActivateApps { get; set; } = [];

    /// <summary>Optional shortcut that activates this profile.</summary>
    public HotkeyBinding Hotkey { get; set; } = new();

    public AudioProfile Duplicate(string newName) => new()
    {
        Id = Guid.NewGuid(),
        Name = newName,
        Rules = Rules.Select(r => r.Clone()).ToList(),
        OthersVolume = OthersVolume,
        AutoActivateApps = [.. AutoActivateApps],
        Hotkey = new HotkeyBinding(), // shortcuts must stay unique
    };
}

public sealed class ProfileRule
{
    public string Target { get; set; } = string.Empty;

    /// <summary>Volume in percent, or null to keep the current volume.</summary>
    public int? Volume { get; set; }

    public bool Mute { get; set; }

    public ProfileRule Clone() => new() { Target = Target, Volume = Volume, Mute = Mute };
}

/// <summary>The four profiles shipped with the app (editable copies are created on first run).</summary>
public static class BuiltInProfiles
{
    public static List<AudioProfile> Create() =>
    [
        new()
        {
            Name = "Gaming",
            Rules =
            [
                new() { Target = MacroTargets.Game, Volume = 100 },
                new() { Target = "discord.exe", Volume = 70 },
                new() { Target = "spotify.exe", Volume = 20 },
                new() { Target = MacroTargets.Browser, Volume = 10 },
            ],
        },
        new()
        {
            Name = "Streaming",
            Rules =
            [
                new() { Target = MacroTargets.Game, Volume = 80 },
                new() { Target = "discord.exe", Volume = 60 },
                new() { Target = "spotify.exe", Volume = 15 },
                new() { Target = MacroTargets.Browser, Volume = 0 },
            ],
        },
        new()
        {
            Name = "Music",
            Rules = [new() { Target = "spotify.exe", Volume = 100 }],
            OthersVolume = 20,
        },
        new()
        {
            Name = "Focus",
            Rules =
            [
                new() { Target = "discord.exe", Mute = true },
                new() { Target = "spotify.exe", Mute = true },
                new() { Target = MacroTargets.Browser, Mute = true },
            ],
        },
    ];
}

/// <summary>Computes what a profile wants for one app. Precedence: exact app > game > browser > others.</summary>
public static class ProfileResolver
{
    public readonly record struct Target(int? Volume, bool? Mute)
    {
        public bool IsEmpty => Volume is null && Mute is null;
    }

    public static Target Resolve(AudioProfile profile, string appKey, bool isGame, bool isBrowser, bool isSystemSounds)
    {
        var rule = profile.Rules.FirstOrDefault(r => string.Equals(r.Target, appKey, StringComparison.OrdinalIgnoreCase))
                   ?? (isGame ? profile.Rules.FirstOrDefault(r => r.Target == MacroTargets.Game) : null)
                   ?? (isBrowser ? profile.Rules.FirstOrDefault(r => r.Target == MacroTargets.Browser) : null);

        if (rule is not null)
        {
            // A rule always decides the mute state, so switching profiles un-mutes what the previous one muted.
            return new Target(rule.Volume is { } v ? Math.Clamp(v, 0, 100) : null, rule.Mute);
        }

        if (profile.OthersVolume is { } others && !isSystemSounds)
        {
            return new Target(Math.Clamp(others, 0, 100), false);
        }

        return default;
    }
}
