using AudioDeck.Core.Macros;
using AudioDeck.Core.Profiles;

namespace AudioDeck.Core.Settings;

/// <summary>First-run content: the built-in profiles and the example macros (disabled, so they never steal keys).</summary>
public static class DefaultContent
{
    private const int VK_1 = 0x31;
    private const int VK_2 = 0x32;
    private const int VK_F9 = 0x78;
    private const int VK_F10 = 0x79;
    private const int VK_F11 = 0x7A;

    public static void EnsureSeeded(AppSettings settings)
    {
        if (settings.DefaultsSeeded)
        {
            return;
        }

        settings.DefaultsSeeded = true;
        if (settings.Profiles.Count == 0)
        {
            settings.Profiles.AddRange(BuiltInProfiles.Create());
        }

        if (settings.Macros.Count == 0)
        {
            var streaming = settings.Profiles.FirstOrDefault(p => p.Name == "Streaming");
            var ctrlAlt = HotkeyModifiers.Control | HotkeyModifiers.Alt;
            settings.Macros.AddRange(
            [
                Example("Discord -5%", ctrlAlt, VK_1, new MacroAction { Type = MacroActionType.VolumeDown, Target = "discord.exe", Value = 5 }),
                Example("Discord +5%", ctrlAlt, VK_2, new MacroAction { Type = MacroActionType.VolumeUp, Target = "discord.exe", Value = 5 }),
                Example("Mute Spotify", HotkeyModifiers.None, VK_F9, new MacroAction { Type = MacroActionType.ToggleMute, Target = "spotify.exe" }),
                Example("Streaming", HotkeyModifiers.None, VK_F10, new MacroAction { Type = MacroActionType.ActivateProfile, Target = streaming?.Id.ToString() }),
                Example("Mute microphone", HotkeyModifiers.None, VK_F11, new MacroAction { Type = MacroActionType.ToggleMicMute }),
            ]);
        }
    }

    private static MacroDefinition Example(string name, HotkeyModifiers modifiers, int vk, MacroAction action) => new()
    {
        Name = name,
        Enabled = false,
        Hotkey = new HotkeyBinding { Modifiers = modifiers, VirtualKey = vk },
        Actions = [action],
    };
}
