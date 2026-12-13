using System.Runtime.InteropServices;
using System.Windows.Interop;
using AudioDeck.App.Controls;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Macros;

namespace AudioDeck.App.Services;

/// <summary>
/// System-wide shortcuts through the documented RegisterHotKey API, on a message-only window.
/// No keyboard hooks, no injection: safe with anti-cheat. Limitations (by design of Windows):
/// a combination already registered by another app cannot be taken, and some games running
/// elevated or with raw input may swallow keys.
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;
    private readonly Dictionary<int, Guid> _registered = [];
    private List<(Guid Id, HotkeyBinding Key)> _desired = [];
    private bool _suspended;
    private int _nextId = 1;

    public HotkeyService()
    {
        // HWND_MESSAGE parent = invisible message-only window.
        _source = new HwndSource(new HwndSourceParameters("AudioDeck.Hotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        _source.AddHook(WndProc);
        HotkeyBox.CaptureChanged += (_, capturing) => Suspend(capturing);
    }

    public event EventHandler<Guid>? Pressed;

    /// <summary>Ids whose combination is already taken by another application.</summary>
    public IReadOnlySet<Guid> Unavailable { get; private set; } = new HashSet<Guid>();

    /// <summary>Replaces every registration. Returns the ids that could not be registered.</summary>
    public IReadOnlySet<Guid> Apply(IEnumerable<(Guid Id, HotkeyBinding Key)> bindings)
    {
        _desired = bindings.Where(b => !b.Key.IsEmpty).ToList();
        return Register();
    }

    private IReadOnlySet<Guid> Register()
    {
        UnregisterAll();
        var failed = new HashSet<Guid>();
        if (!_suspended)
        {
            foreach (var (id, key) in _desired)
            {
                var hotkeyId = _nextId++;
                if (_nextId > 0xBFFF)
                {
                    _nextId = 1;
                }

                if (RegisterHotKey(_source.Handle, hotkeyId, (uint)key.Modifiers | MOD_NOREPEAT, (uint)key.VirtualKey))
                {
                    _registered[hotkeyId] = id;
                }
                else
                {
                    failed.Add(id);
                    Log.Warn($"Hotkey {KeyNames.Format(key)} unavailable (error {Marshal.GetLastPInvokeError()}).");
                }
            }

            Unavailable = failed;
        }

        return Unavailable;
    }

    /// <summary>While the user records a shortcut, release every key so it reaches the HotkeyBox.</summary>
    private void Suspend(bool suspend)
    {
        if (_suspended == suspend)
        {
            return;
        }

        _suspended = suspend;
        if (suspend)
        {
            UnregisterAll();
        }
        else
        {
            Register();
        }
    }

    private void UnregisterAll()
    {
        foreach (var id in _registered.Keys)
        {
            UnregisterHotKey(_source.Handle, id);
        }

        _registered.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && _registered.TryGetValue(wParam.ToInt32(), out var id))
        {
            handled = true;
            try
            {
                Pressed?.Invoke(this, id);
            }
            catch (Exception ex)
            {
                Log.Error("Hotkey handler failed", ex);
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
