using System.Windows.Threading;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>
/// Debounced settings persistence: bursts of changes (dragging channels, zooming) become one
/// atomic write ~0.6 s after the last change. <see cref="Flush"/> writes immediately (on exit).
/// </summary>
public sealed class SettingsSaver
{
    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer;
    private bool _disabled;

    public SettingsSaver(SettingsStore store, AppSettings settings)
    {
        _store = store;
        _settings = settings;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
        _timer.Tick += (_, _) => Flush();
    }

    public void Request()
    {
        if (_disabled)
        {
            return;
        }

        _timer.Stop();
        _timer.Start();
    }

    public void Flush()
    {
        _timer.Stop();
        if (!_disabled)
        {
            _store.Save(_settings);
        }
    }

    /// <summary>Stops all further writes (the settings file was replaced and the app is restarting).</summary>
    public void Disable()
    {
        _timer.Stop();
        _disabled = true;
    }
}
