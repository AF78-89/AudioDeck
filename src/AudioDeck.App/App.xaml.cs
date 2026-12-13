using System.ComponentModel;
using System.Diagnostics;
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

/// <summary>Composition root: settings, theme, localization, audio, automation, tray and windows.</summary>
public partial class App : Application
{
    private WindowsAudioEngine? _engine;
    private WindowsDeviceService? _devices;
    private ChannelRegistry? _registry;
    private MixerViewModel? _mixer;
    private MainViewModel? _main;
    private MainWindow? _mainWindow;
    private MiniMixerWindow? _miniWindow;
    private SettingsSaver? _saver;
    private UpdateService? _updates;
    private HotkeyService? _hotkeys;
    private ProfileService? _profiles;
    private MacroService? _macros;
    private TrayService? _tray;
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
        DefaultContent.EnsureSeeded(Settings);
        _saver = new SettingsSaver(SettingsStore, Settings);
        var save = _saver.Request;

        ThemeService.ApplyAccent(Settings.AccentColor);
        Loc.Apply(Settings.Language);

        // ---- audio
        var uiContext = new DispatcherSynchronizationContext(Dispatcher);
        _engine = new WindowsAudioEngine(uiContext);
        _devices = new WindowsDeviceService(uiContext);
        _registry = new ChannelRegistry(_engine);
        _mixer = new MixerViewModel(_engine, _registry, Settings, save);

        // ---- automation
        var games = new GameService(Settings, _registry, save);
        _profiles = new ProfileService(Settings, _registry, games, save);
        var overlay = new OverlayService(Settings.Overlay, () => Settings.EnableAnimations)
        {
            IconForApp = key => _mixer?.Channels.FirstOrDefault(c => c.Key.Value == key)?.Icon,
        };
        _hotkeys = new HotkeyService();
        var control = new MixerControl(_registry, _devices, _profiles, games);
        _macros = new MacroService(Settings, _hotkeys, control, _profiles, overlay);
        _mixer.IsGameFunc = games.IsGame;
        _mixer.ToggleGameAction = games.Toggle;
        _mixer.ShortcutsFor = _macros.ShortcutsFor;
        _macros.Changed += (_, _) => _mixer.RefreshAnnotations();
        games.Changed += (_, _) => _mixer.RefreshAnnotations();

        // ---- view models
        _updates = new UpdateService(Settings, save, beforeRestart: () =>
        {
            _saver.Flush();
            _engine?.Dispose();
        });
        _main = new MainViewModel(_engine, _mixer, _updates, Settings, save);
        _main.PropertyChanged += OnMainPropertyChanged;
        var catalog = new TargetCatalog(Settings, _registry, _devices);
        var macrosVm = new MacrosViewModel(Settings, _macros, catalog, save);
        var profilesVm = new ProfilesViewModel(Settings, _profiles, catalog);
        var devicesVm = new DevicesViewModel(_devices, _mixer);
        var settingsVm = new SettingsViewModel(Settings, SettingsStore, save, _main, overlay, RestartApp);
        Loc.LanguageChanged += (_, _) => settingsVm.RefreshLocalization();
        _main.AttachPages(macrosVm, profilesVm, devicesVm, settingsVm, _profiles);

        // ---- tray
        _tray = new TrayService();
        _tray.OpenRequested += (_, _) => ShowMainWindow();
        _tray.MiniMixerRequested += (_, _) => _main.IsMiniMixerOpen = true;
        _tray.ToggleMicRequested += (_, _) =>
        {
            if (_devices.Microphone is { } mic)
            {
                _devices.SetMicrophoneMuted(!mic.IsMuted);
            }
        };
        _tray.ProfileRequested += (_, id) => _profiles.Activate(id);
        _tray.ExitRequested += (_, _) => ExitApp();
        _devices.MicrophoneChanged += (_, _) => UpdateTray();
        _profiles.PropertyChanged += (_, _) => UpdateTray();
        _profiles.ProfilesChanged += (_, _) => UpdateTray();
        Loc.LanguageChanged += (_, _) => UpdateTray();
        UpdateTray();

        // ---- windows
        _mainWindow = new MainWindow(_main, Settings)
        {
            ShouldHideInsteadOfClose = () => !_shuttingDown && Settings.General.CloseToTray,
            MinimizeToTray = () => Settings.General.MinimizeToTray,
        };
        _mainWindow.HiddenToTray += (_, _) => ShowTrayHintOnce();
        _mainWindow.ClosingForShutdown += (_, _) => ExitApp();
        MainWindow = _mainWindow;

        var startHidden = Program.StartedMinimized && Settings.General.StartMinimized;
        if (!startHidden)
        {
            _mainWindow.Show();
        }

        SyncMiniMixer();

        // ---- start
        _engine.Start();
        _devices.Start();
        _macros.Reload();
        _profiles.Start();
        _updates.Start();
        if (Settings.General.StartWithWindows)
        {
            StartupRegistration.Apply(true); // refresh the path (it changes when the app moves)
        }

        SingleInstance.ListenForActivation(ShowMainWindow);
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        Log.Info(startHidden ? "Started hidden in the tray." : "Main window shown.");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _saver?.Flush();
        _updates?.ApplyPendingOnExit();
        _tray?.Dispose();
        _hotkeys?.Dispose();
        _mixer?.Dispose();
        _registry?.Dispose();
        _devices?.Dispose();
        _engine?.Dispose();
        Log.Info("AudioDeck exited.");
        base.OnExit(e);
    }

    /// <summary>Opens the main window from the tray, the Mini Mixer or a second launch.</summary>
    private void ShowMainWindow() => _mainWindow?.BringToFront();

    private void ExitApp()
    {
        if (_shuttingDown)
        {
            return;
        }

        _shuttingDown = true;
        _miniWindow?.Close();
        _mainWindow?.SaveState();
        Shutdown();
    }

    /// <summary>Restart after importing/resetting settings (the new file must not be overwritten on exit).</summary>
    private void RestartApp()
    {
        _saver?.Disable();
        SingleInstance.Release();
        if (Environment.ProcessPath is { } exe)
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
        }

        _shuttingDown = true;
        _miniWindow?.Close();
        Shutdown();
    }

    private void ShowTrayHintOnce()
    {
        if (Settings.General.TrayHintShown)
        {
            return;
        }

        Settings.General.TrayHintShown = true;
        _saver?.Request();
        _tray?.ShowHint("AudioDeck", Loc.Get("Tray.Hint"));
    }

    private void UpdateTray()
    {
        if (_tray is null || _devices is null || _profiles is null)
        {
            return;
        }

        _tray.Update(_devices.Microphone is not null, _devices.Microphone?.IsMuted ?? false, Settings.Profiles, Settings.ActiveProfileId);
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
            var vm = new MiniMixerViewModel(_mixer, Settings.MiniMixer, _saver.Request, ShowMainWindow);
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
