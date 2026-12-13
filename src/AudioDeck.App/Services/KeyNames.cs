using System.Windows.Input;
using AudioDeck.Core.Macros;

namespace AudioDeck.App.Services;

/// <summary>Human-readable key combinations ("Ctrl + Alt + 1", "F9", "Volume +").</summary>
public static class KeyNames
{
    public static string Format(HotkeyBinding? binding)
    {
        if (binding is null || binding.IsEmpty)
        {
            return string.Empty;
        }

        var parts = new List<string>(5);
        if (binding.Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (binding.Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (binding.Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (binding.Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(KeyName(KeyInterop.KeyFromVirtualKey(binding.VirtualKey)));
        return string.Join(" + ", parts);
    }

    public static string KeyName(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
        >= Key.NumPad0 and <= Key.NumPad9 => "Num " + (key - Key.NumPad0),
        Key.OemPlus => "+",
        Key.OemMinus => "-",
        Key.OemComma => ",",
        Key.OemPeriod => ".",
        Key.Add => "Num +",
        Key.Subtract => "Num -",
        Key.Multiply => "Num *",
        Key.Divide => "Num /",
        Key.Prior => "Page Up",
        Key.Next => "Page Down",
        Key.Return => "Enter",
        Key.Back => "Backspace",
        Key.Capital => "Caps Lock",
        Key.Snapshot => "Print Screen",
        Key.Scroll => "Scroll Lock",
        Key.VolumeUp => "Volume +",
        Key.VolumeDown => "Volume -",
        Key.VolumeMute => "Mute",
        Key.MediaPlayPause => "Play/Pause",
        Key.MediaNextTrack => "Next track",
        Key.MediaPreviousTrack => "Previous track",
        Key.MediaStop => "Stop",
        _ => key.ToString(),
    };
}
