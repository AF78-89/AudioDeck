using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioDeck.App.Services;
using AudioDeck.Core.Macros;

namespace AudioDeck.App.Controls;

/// <summary>
/// Click, then press a key combination. Esc cancels, Backspace/Delete clears.
/// While it has focus, global hotkeys are suspended so the pressed keys reach the box.
/// </summary>
public sealed class HotkeyBox : TextBox
{
    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(HotkeyBinding), typeof(HotkeyBox),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((HotkeyBox)d).Refresh()));

    /// <summary>Raised when any HotkeyBox starts/stops capturing (true = capturing).</summary>
    public static event EventHandler<bool>? CaptureChanged;

    public HotkeyBox()
    {
        // Implicit styles only match the exact type: reuse the app's TextBox style explicitly.
        SetResourceReference(StyleProperty, typeof(TextBox));
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        Cursor = Cursors.Hand;
        IsUndoEnabled = false;
        ContextMenu = null;
        Loc.LanguageChanged += (_, _) => Refresh();
        Loaded += (_, _) => Refresh();
    }

    public HotkeyBinding? Hotkey
    {
        get => (HotkeyBinding?)GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        CaptureChanged?.Invoke(this, true);
        Text = Loc.Get("Hotkey.PressKeys");
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        CaptureChanged?.Invoke(this, false);
        Refresh();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = ToModifiers(Keyboard.Modifiers);

        switch (key)
        {
            case Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin:
                Text = KeyNames.Format(new HotkeyBinding { Modifiers = modifiers, VirtualKey = 0 }) is { Length: > 0 } s ? s : PartialText(modifiers);
                return;
            case Key.Escape when modifiers == HotkeyModifiers.None:
                Keyboard.ClearFocus();
                return;
            case Key.Back or Key.Delete when modifiers == HotkeyModifiers.None:
                Hotkey = new HotkeyBinding();
                Keyboard.ClearFocus();
                return;
            case Key.Tab when modifiers == HotkeyModifiers.None:
                e.Handled = false; // keep keyboard navigation working
                return;
        }

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0)
        {
            return;
        }

        Hotkey = new HotkeyBinding { Modifiers = modifiers, VirtualKey = vk };
        Keyboard.ClearFocus();
    }

    private static string PartialText(HotkeyModifiers modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        return string.Join(" + ", parts) + " + …";
    }

    private static HotkeyModifiers ToModifiers(ModifierKeys keys)
    {
        var m = HotkeyModifiers.None;
        if (keys.HasFlag(ModifierKeys.Control))
        {
            m |= HotkeyModifiers.Control;
        }

        if (keys.HasFlag(ModifierKeys.Alt))
        {
            m |= HotkeyModifiers.Alt;
        }

        if (keys.HasFlag(ModifierKeys.Shift))
        {
            m |= HotkeyModifiers.Shift;
        }

        if (keys.HasFlag(ModifierKeys.Windows))
        {
            m |= HotkeyModifiers.Windows;
        }

        return m;
    }

    private void Refresh()
    {
        if (IsKeyboardFocused)
        {
            return;
        }

        Text = Hotkey is { IsEmpty: false } h ? KeyNames.Format(h) : Loc.Get("Hotkey.None");
    }
}
