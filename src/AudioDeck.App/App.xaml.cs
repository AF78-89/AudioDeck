using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using AudioDeck.App.Services;
using AudioDeck.App.ViewModels;
using AudioDeck.Audio.Windows;
using AudioDeck.Core;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;
using Microsoft.Win32;

namespace AudioDeck.App;

/// <summary>Composition root: wires settings, theme, localization, audio engine and windows.</summary>
public partial class App : Application
{
    private WindowsAudioEngine? _engine;
    private ChannelRegistry? _registry;
    private MixerViewModel? _mixer;
    private MainViewModel? _main;
    private MainWindow? _mainWindow;
    private MiniMixerWindow? _miniWindow;
    private SettingsSaver? _saver;
    private UpdateService? _updates;
    private bool _shuttingDown;

    internal SettingsStore SettingsStore { get; private set; } = null!;

    internal AppSettings Settings { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Log.Initialize(AppPaths.LogDirectory);
        Log.Info($"AudioDeck starting. OS {Environment.OSVersion}, .NET {Environment.Version}, 64-bit process: {Environment.Is64BitProcess}");
        RegisterCrashHandlers();

        SettingsStore = new SettingsStore(AppPaths.SettingsFile);
        Settings = SettingsStore.Load();
        _saver = new SettingsSaver(SettingsStore, Settings);

        ThemeService.ApplyAccent(Settings.AccentColor);
        Loc.Apply(Settings.Language);

        // Engine events are marshalled to this (UI) thread.
        var uiContext = new DispatcherSynchronizationContext(Dispatcher);
        _engine = new WindowsAudioEngine(uiContext);
        _registry = new ChannelRegistry(_engine);
        _mixer = new MixerViewModel(_engine, _registry, Settings, _saver.Request);
        _updates = new UpdateService(Settings, _saver.Request, beforeRestart: () =>
        {
            _saver.Flush();
            _engine?.Dispose();
        });
        _main = new MainViewModel(_engine, _mixer, _updates, Settings, _saver.Request);
        _main.PropertyChanged += OnMainPropertyChanged;

        _mainWindow = new MainWindow(_main, Settings);
        _mainWindow.ClosingForShutdown += (_, _) =>
        {
            // Keep "Mini Mixer open" as saved, so it comes back next launch.
            _shuttingDown = true;
            _miniWindow?.Close();
        };
        MainWindow = _mainWindow;
        _mainWindow.Show();

        SyncMiniMixer();
        _engine.Start();
        _updates.Start();

        // Sleep/hibernate can invalidate audio endpoints; re-enumerate on resume.
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _saver?.Flush();
        _updates?.ApplyPendingOnExit();
        _mixer?.Dispose();
        _registry?.Dispose();
        _engine?.Dispose();
        Log.Info("AudioDeck exited.");
        base.OnExit(e);
    }

    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsMiniMixerOpen))
        {
            SyncMiniMixer();
        }
    }

    /// <summary>Opens or closes the Mini Mixer window to match the setting.</summary>
    private void SyncMiniMixer()
    {
        if (_main is null || _mixer is null || _saver is null)
        {
            return;
        }

        if (_main.IsMiniMixerOpen && _miniWindow is null)
        {
            var vm = new MiniMixerViewModel(_mixer, Settings.MiniMixer, _saver.Request, () => _mainWindow?.BringToFront());
            _miniWindow = new MiniMixerWindow(vm, Settings.MiniMixer);
            _miniWindow.Closed += (_, _) =>
            {
                _miniWindow = null;
                if (!_shuttingDown)
                {
                    _main.IsMiniMixerOpen = false;
                }
            };
            _miniWindow.Show();
        }
        else if (!_main.IsMiniMixerOpen && _miniWindow is not null)
        {
            _miniWindow.Close();
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            Log.Info("System resumed; restarting audio engine.");
            Dispatcher.InvokeAsync(() => _engine?.Restart());
        }
    }

    private void RegisterCrashHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            // Keep running: a mixer that survives one bad frame is better than a crash mid-game.
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled exception (terminating)", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };
    }
}
