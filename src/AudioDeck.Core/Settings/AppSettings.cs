using System.Text.Json.Serialization;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Profiles;

namespace AudioDeck.Core.Settings;

/// <summary>
/// User preferences persisted as JSON in %APPDATA%\AudioDeck\settings.json.
/// Lives outside the install folder so Steam updates and reinstalls never touch it.
/// Add new properties with safe defaults; bump <see cref="CurrentSchemaVersion"/> only for breaking changes.
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;
    public const string DefaultAccent = "#5B6CFF";
    public const double MinUiScale = 0.8;
    public const double MaxUiScale = 2.0;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>"auto" (follow Windows), "en" or "pt-PT".</summary>
    public string Language { get; set; } = "auto";

    /// <summary>Accent colour as #RRGGBB.</summary>
    public string AccentColor { get; set; } = DefaultAccent;

    public bool EnableAnimations { get; set; } = true;

    /// <summary>VU meter refresh rate in Hz (10..60).</summary>
    public int MeterRefreshHz { get; set; } = 30;

    /// <summary>UI scale multiplier on top of Windows DPI, for reading from a distance.</summary>
    public double UiScale { get; set; } = 1.0;

    /// <summary>
    /// Check GitHub Releases for new versions (installed builds only). This is the only network
    /// access AudioDeck makes; turning it off makes the app fully offline.
    /// </summary>
    public bool CheckForUpdates { get; set; } = true;

    public MixerLayoutSettings Mixer { get; set; } = new();

    public MainWindowSettings Window { get; set; } = new();

    public MiniMixerSettings MiniMixer { get; set; } = new();

    public GeneralSettings General { get; set; } = new();

    public OverlaySettings Overlay { get; set; } = new();

    public GameSettings Games { get; set; } = new();

    public List<MacroDefinition> Macros { get; set; } = [];

    public List<AudioProfile> Profiles { get; set; } = [];

    /// <summary>Profile currently applied (null = none).</summary>
    public Guid? ActiveProfileId { get; set; }

    /// <summary>Default step (percent) proposed for new volume up/down actions.</summary>
    public int DefaultVolumeStep { get; set; } = 5;

    /// <summary>Set once the built-in profiles and example macros were added (never re-added after deletion).</summary>
    public bool DefaultsSeeded { get; set; }

    /// <summary>Clamps values that may have been hand-edited or written by an older build.</summary>
    public AppSettings Normalize()
    {
        SchemaVersion = CurrentSchemaVersion;
        Language = Language is "auto" or "en" or "pt-PT" ? Language : "auto";
        AccentColor = IsHexColor(AccentColor) ? AccentColor.ToUpperInvariant() : DefaultAccent;
        MeterRefreshHz = Math.Clamp(MeterRefreshHz, 10, 60);
        UiScale = NormalizeScale(UiScale);
        Mixer = (Mixer ?? new MixerLayoutSettings()).Normalize();
        Window ??= new MainWindowSettings();
        Window.Placement = Window.Placement?.IsValid == true ? Window.Placement : null;
        MiniMixer ??= new MiniMixerSettings();
        MiniMixer.Placement = MiniMixer.Placement?.IsValid == true ? MiniMixer.Placement : null;
        General ??= new GeneralSettings();
        Overlay = (Overlay ?? new OverlaySettings()).Normalize();
        Games ??= new GameSettings();
        Games.ForcedGames = (Games.ForcedGames ?? []).Select(k => k.ToLowerInvariant()).Distinct().ToList();
        Games.NotGames = (Games.NotGames ?? []).Select(k => k.ToLowerInvariant()).Distinct().ToList();
        DefaultVolumeStep = Math.Clamp(DefaultVolumeStep, 1, 25);

        Macros = (Macros ?? []).Where(m => m is not null).DistinctBy(m => m.Id).ToList();
        foreach (var m in Macros)
        {
            m.Name ??= string.Empty;
            m.Hotkey ??= new HotkeyBinding();
            m.Actions = (m.Actions ?? []).Where(a => a is not null && Enum.IsDefined(a.Type)).ToList();
        }

        Profiles = (Profiles ?? []).Where(p => p is not null).DistinctBy(p => p.Id).ToList();
        foreach (var p in Profiles)
        {
            p.Name ??= string.Empty;
            p.Hotkey ??= new HotkeyBinding();
            p.Rules = (p.Rules ?? []).Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Target)).ToList();
            p.AutoActivateApps = (p.AutoActivateApps ?? []).Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a.Trim().ToLowerInvariant()).Distinct().ToList();
            p.OthersVolume = p.OthersVolume is { } v ? Math.Clamp(v, 0, 100) : null;
        }

        if (ActiveProfileId is { } active && Profiles.All(p => p.Id != active))
        {
            ActiveProfileId = null;
        }
        return this;
    }

    /// <summary>Clamps and snaps the UI scale to 5% steps.</summary>
    public static double NormalizeScale(double scale) =>
        double.IsFinite(scale) ? Math.Round(Math.Clamp(scale, MinUiScale, MaxUiScale) * 20) / 20 : 1.0;

    private static readonly System.Buffers.SearchValues<char> HexDigits =
        System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");

    internal static bool IsHexColor(string? s) =>
        s is { Length: 7 } && s[0] == '#' && !s.AsSpan(1).ContainsAnyExcept(HexDigits);
}

/// <summary>How channels are laid out in the mixer.</summary>
public enum ChannelLayoutMode
{
    /// <summary>Vertical faders, switching to compact rows on portrait or very short windows.</summary>
    Auto,

    /// <summary>Always mixing-desk style vertical faders.</summary>
    Faders,

    /// <summary>Always compact rows with horizontal sliders.</summary>
    Compact,
}

/// <summary>Channel organisation. Every list stores <see cref="Audio.AppKey"/> values (executable names).</summary>
public sealed class MixerLayoutSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter<ChannelLayoutMode>))]
    public ChannelLayoutMode Mode { get; set; } = ChannelLayoutMode.Auto;

    /// <summary>User-defined order (drag and drop). Remembers positions of apps that are currently closed.</summary>
    public List<string> Order { get; set; } = [];

    /// <summary>Favourite channels: shown first, kept visible while the app is closed, shown in the Mini Mixer.</summary>
    public List<PinnedApp> Pinned { get; set; } = [];

    /// <summary>Channels the user chose to hide from the mixer.</summary>
    public List<string> Hidden { get; set; } = [];

    public bool IsPinned(string key) => Pinned.Any(p => p.Key == key);

    public bool IsHidden(string key) => Hidden.Contains(key);

    public MixerLayoutSettings Normalize()
    {
        Order = Clean(Order);
        Hidden = Clean(Hidden);
        Pinned = (Pinned ?? [])
            .Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Key))
            .Select(p => new PinnedApp
            {
                Key = p.Key.Trim().ToLowerInvariant(),
                DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? p.Key.Trim() : p.DisplayName.Trim(),
                ExecutablePath = string.IsNullOrWhiteSpace(p.ExecutablePath) ? null : p.ExecutablePath,
            })
            .DistinctBy(p => p.Key)
            .ToList();

        // A pinned channel can never be hidden.
        Hidden.RemoveAll(IsPinned);
        if (!Enum.IsDefined(Mode))
        {
            Mode = ChannelLayoutMode.Auto;
        }

        return this;
    }

    private static List<string> Clean(List<string>? keys) =>
        (keys ?? [])
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim().ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();
}

public sealed class PinnedApp
{
    public string Key { get; set; } = string.Empty;

    /// <summary>Last known friendly name, shown while the app is closed.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Last known executable path, used for the icon while the app is closed.</summary>
    public string? ExecutablePath { get; set; }
}

public sealed class MainWindowSettings
{
    public NativePlacement? Placement { get; set; }

    public bool AlwaysOnTop { get; set; }

    public bool SidebarVisible { get; set; } = true;

    /// <summary>Hides the title bar (the top edge stays draggable).</summary>
    public bool Borderless { get; set; }

    public bool Fullscreen { get; set; }
}

public sealed class GeneralSettings
{
    public bool StartWithWindows { get; set; }

    /// <summary>When started with Windows (or with --minimized), start hidden in the system tray.</summary>
    public bool StartMinimized { get; set; } = true;

    /// <summary>Minimizing hides the window to the system tray.</summary>
    public bool MinimizeToTray { get; set; }

    /// <summary>Closing the window keeps AudioDeck running in the tray (hotkeys and profiles keep working).</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>The "AudioDeck is still running in the tray" notification was shown once.</summary>
    public bool TrayHintShown { get; set; }
}

public enum OverlayPosition
{
    TopLeft,
    TopCenter,
    TopRight,
    BottomLeft,
    BottomCenter,
    BottomRight,
}

public enum OverlayMonitor
{
    /// <summary>Monitor where the mouse pointer is (usually the game's monitor).</summary>
    Cursor,
    Primary,
}

/// <summary>On-screen display shown when a macro changes something.</summary>
public sealed class OverlaySettings
{
    public bool Enabled { get; set; } = true;

    [JsonConverter(typeof(JsonStringEnumConverter<OverlayPosition>))]
    public OverlayPosition Position { get; set; } = OverlayPosition.TopRight;

    [JsonConverter(typeof(JsonStringEnumConverter<OverlayMonitor>))]
    public OverlayMonitor Monitor { get; set; } = OverlayMonitor.Cursor;

    public int DurationMs { get; set; } = 1800;

    public double Scale { get; set; } = 1.0;

    public double Opacity { get; set; } = 0.95;

    public OverlaySettings Normalize()
    {
        DurationMs = Math.Clamp(DurationMs, 600, 8000);
        Scale = double.IsFinite(Scale) ? Math.Clamp(Scale, 0.75, 2.0) : 1.0;
        Opacity = double.IsFinite(Opacity) ? Math.Clamp(Opacity, 0.3, 1.0) : 0.95;
        if (!Enum.IsDefined(Position))
        {
            Position = OverlayPosition.TopRight;
        }

        if (!Enum.IsDefined(Monitor))
        {
            Monitor = OverlayMonitor.Cursor;
        }

        return this;
    }
}

public sealed class GameSettings
{
    /// <summary>Apps the user marked as games.</summary>
    public List<string> ForcedGames { get; set; } = [];

    /// <summary>Apps the user marked as "not a game".</summary>
    public List<string> NotGames { get; set; } = [];
}

public sealed class MiniMixerSettings
{
    public bool IsOpen { get; set; }

    public bool AlwaysOnTop { get; set; } = true;

    public NativePlacement? Placement { get; set; }
}

/// <summary>
/// Win32 WINDOWPLACEMENT normal-position rectangle (workspace coordinates, physical pixels).
/// Restoring through SetWindowPlacement puts the window back on the right monitor with the
/// right DPI, and Windows moves it on-screen if that monitor is gone.
/// </summary>
public sealed class NativePlacement
{
    public int Left { get; set; }

    public int Top { get; set; }

    public int Right { get; set; }

    public int Bottom { get; set; }

    public bool Maximized { get; set; }

    [JsonIgnore]
    public bool IsValid => Right - Left >= 200 && Bottom - Top >= 150 && Right - Left <= 32767 && Bottom - Top <= 32767;
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(List<AudioProfile>))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
