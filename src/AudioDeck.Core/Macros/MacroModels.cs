using System.Text.Json.Serialization;

namespace AudioDeck.Core.Macros;

/// <summary>Same values as the Win32 MOD_* flags used by RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A key combination. <see cref="VirtualKey"/> is a Win32 virtual-key code (0 = not set).</summary>
public sealed class HotkeyBinding
{
    public HotkeyModifiers Modifiers { get; set; }

    public int VirtualKey { get; set; }

    [JsonIgnore]
    public bool IsEmpty => VirtualKey == 0;

    public bool SameAs(HotkeyBinding? other) =>
        other is not null && !IsEmpty && other.VirtualKey == VirtualKey && other.Modifiers == Modifiers;

    public HotkeyBinding Clone() => new() { Modifiers = Modifiers, VirtualKey = VirtualKey };
}

public enum MacroActionType
{
    VolumeUp,
    VolumeDown,
    SetVolume,
    Mute,
    Unmute,
    ToggleMute,
    MasterVolumeUp,
    MasterVolumeDown,
    SetMasterVolume,
    ToggleMasterMute,
    MuteAll,
    MuteAllExceptGame,
    UnmuteAll,
    ToggleMicMute,
    NextOutputDevice,
    SetOutputDevice,
    ActivateProfile,
}

/// <summary>Special targets usable instead of an app key.</summary>
public static class MacroTargets
{
    /// <summary>Whatever game is currently detected (see GameDetector).</summary>
    public const string Game = "@game";

    /// <summary>All running browsers (Chrome, Edge, Firefox, Opera, Brave...).</summary>
    public const string Browser = "@browser";
}

/// <summary>
/// One step of a macro. <see cref="Target"/> meaning depends on <see cref="Type"/>:
/// app key / <see cref="MacroTargets"/> for per-app actions, device id for SetOutputDevice,
/// profile id for ActivateProfile. <see cref="Value"/> is a step or absolute volume in percent.
/// </summary>
public sealed class MacroAction
{
    [JsonConverter(typeof(JsonStringEnumConverter<MacroActionType>))]
    public MacroActionType Type { get; set; }

    public string? Target { get; set; }

    public int Value { get; set; } = 5;

    public MacroAction Clone() => new() { Type = Type, Target = Target, Value = Value };

    public static bool NeedsAppTarget(MacroActionType type) =>
        type is MacroActionType.VolumeUp or MacroActionType.VolumeDown or MacroActionType.SetVolume
            or MacroActionType.Mute or MacroActionType.Unmute or MacroActionType.ToggleMute;

    public static bool NeedsValue(MacroActionType type) =>
        type is MacroActionType.VolumeUp or MacroActionType.VolumeDown or MacroActionType.SetVolume
            or MacroActionType.MasterVolumeUp or MacroActionType.MasterVolumeDown or MacroActionType.SetMasterVolume;
}

public sealed class MacroDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public HotkeyBinding Hotkey { get; set; } = new();

    public List<MacroAction> Actions { get; set; } = [];

    public MacroDefinition Duplicate(string newName) => new()
    {
        Id = Guid.NewGuid(),
        Name = newName,
        Enabled = false, // a duplicate would conflict with the original until its key is changed
        Hotkey = Hotkey.Clone(),
        Actions = Actions.Select(a => a.Clone()).ToList(),
    };
}
