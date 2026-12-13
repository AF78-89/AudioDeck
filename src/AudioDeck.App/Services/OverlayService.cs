using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AudioDeck.App.Infrastructure;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Settings;
using Forms = System.Windows.Forms;

namespace AudioDeck.App.Services;

/// <summary>Content of the overlay card.</summary>
public sealed class OverlayContent : ObservableObject
{
    public string Title { get; init; } = string.Empty;

    public ImageSource? Icon { get; init; }

    public Geometry? Glyph { get; init; }

    public bool HasVolume { get; init; }

    public double BarWidth { get; init; }

    public string PercentText { get; init; } = string.Empty;

    public string? Detail { get; init; }

    public bool Muted { get; init; }
}

/// <summary>
/// Shows a small, click-through, non-activating on-screen display after macro actions.
/// Works over windowed and borderless-fullscreen games; Windows does not allow normal windows over
/// exclusive-fullscreen games (no injection is used, by design), so it is not visible there.
/// </summary>
public sealed class OverlayService
{
    private const double BarLength = 180;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;

    private readonly OverlaySettings _settings;
    private readonly Func<bool> _animations;
    private readonly DispatcherTimer _hideTimer;
    private OverlayWindow? _window;

    public OverlayService(OverlaySettings settings, Func<bool> animationsEnabled)
    {
        _settings = settings;
        _animations = animationsEnabled;
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(settings.DurationMs) };
        _hideTimer.Tick += (_, _) => Hide();
    }

    /// <summary>Optional: resolves an app icon for the overlay (set by the app).</summary>
    public Func<string, ImageSource?>? IconForApp { get; set; }

    public void Show(MacroFeedback feedback, bool force = false)
    {
        if (!_settings.Enabled && !force)
        {
            return;
        }

        var hasVolume = feedback.Volume is not null && feedback.Kind == FeedbackKind.Volume;
        var percent = feedback.Volume is { } v ? VolumeMath.ToPercent(v) : 0;
        var content = new OverlayContent
        {
            Title = feedback.Title,
            Icon = feedback.AppKey is { } app ? IconForApp?.Invoke(app) : null,
            Glyph = Glyph(feedback),
            HasVolume = hasVolume,
            BarWidth = feedback.Muted ? 0 : BarLength * percent / 100.0,
            PercentText = feedback.Muted ? Loc.Get("Channel.Muted") : $"{percent}%",
            Detail = DetailFor(feedback, hasVolume),
            Muted = feedback.Muted,
        };

        _window ??= new OverlayWindow();
        _window.DataContext = content;
        _window.SetScale(_settings.Scale);
        _window.BeginAnimation(UIElement.OpacityProperty, null); // drop any finished fade so the local value applies
        _window.Opacity = _settings.Opacity;
        _window.Show();
        _window.UpdateLayout();
        Position(_window);

        if (_animations())
        {
            _window.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, _settings.Opacity, TimeSpan.FromMilliseconds(120)));
        }

        _hideTimer.Stop();
        _hideTimer.Interval = TimeSpan.FromMilliseconds(_settings.DurationMs);
        _hideTimer.Start();
    }

    private static string? DetailFor(MacroFeedback f, bool hasVolume) => f.Kind switch
    {
        FeedbackKind.Microphone => Loc.Get(f.Muted ? "Overlay.MicMuted" : "Overlay.MicOn"),
        FeedbackKind.Device => Loc.Get("Overlay.OutputDevice"),
        FeedbackKind.Profile => Loc.Get("Overlay.ProfileActivated"),
        FeedbackKind.MuteAll => Loc.Get(f.Muted ? "Overlay.AllMuted" : "Overlay.AllUnmuted"),
        _ when !hasVolume && f.Muted => Loc.Get("Channel.Muted"),
        _ => null,
    };

    private static Geometry? Glyph(MacroFeedback f)
    {
        var key = f.Kind switch
        {
            FeedbackKind.Microphone => "Icon.Mic",
            FeedbackKind.Device => "Icon.Devices",
            FeedbackKind.Profile => "Icon.Profiles",
            _ => f.Muted ? "Icon.Muted" : "Icon.Volume",
        };
        return Application.Current.TryFindResource(key) as Geometry;
    }

    private void Hide()
    {
        _hideTimer.Stop();
        if (_window is null)
        {
            return;
        }

        if (_animations())
        {
            var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (_, _) => _window?.Hide();
            _window.BeginAnimation(UIElement.OpacityProperty, fade);
        }
        else
        {
            _window.Hide();
        }
    }

    /// <summary>Places the card in the configured corner of the chosen monitor (physical pixels).</summary>
    private void Position(Window window)
    {
        var screen = _settings.Monitor == OverlayMonitor.Primary
            ? Forms.Screen.PrimaryScreen ?? Forms.Screen.AllScreens[0]
            : Forms.Screen.FromPoint(Forms.Cursor.Position);
        var area = screen.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        var width = (int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY);
        const int margin = 24;

        var x = _settings.Position switch
        {
            OverlayPosition.TopLeft or OverlayPosition.BottomLeft => area.Left + margin,
            OverlayPosition.TopCenter or OverlayPosition.BottomCenter => area.Left + ((area.Width - width) / 2),
            _ => area.Right - width - margin,
        };
        var y = _settings.Position is OverlayPosition.TopLeft or OverlayPosition.TopCenter or OverlayPosition.TopRight
            ? area.Top + margin
            : area.Bottom - height - margin;

        var hwnd = new WindowInteropHelper(window).Handle;
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
}
