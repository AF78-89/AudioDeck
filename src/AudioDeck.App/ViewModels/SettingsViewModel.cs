using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Settings;
using Microsoft.Win32;

namespace AudioDeck.App.ViewModels;

public sealed record AccentOption(string Hex, string Name);

/// <summary>Settings page. Every change is applied immediately and saved.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly Action _requestSave;
    private readonly MainViewModel _main;
    private readonly OverlayService _overlay;
    private readonly Action _restart;
    private string _customAccent;

    public SettingsViewModel(AppSettings settings, SettingsStore store, Action requestSave, MainViewModel main, OverlayService overlay, Action restart)
    {
        _settings = settings;
        _store = store;
        _requestSave = requestSave;
        _main = main;
        _overlay = overlay;
        _restart = restart;
        _customAccent = settings.AccentColor;

        SelectAccentCommand = new RelayCommand<string>(hex => AccentColor = hex ?? AppSettings.DefaultAccent);
        TestOverlayCommand = new RelayCommand(() => _overlay.Show(new MacroFeedback(FeedbackKind.Volume, "Discord", null, 0.7f, false), force: true));
        ExportCommand = new RelayCommand(Export);
        ImportCommand = new RelayCommand(Import);
        ResetCommand = new RelayCommand(Reset);
        OpenLogsCommand = new RelayCommand(() => OpenFolder(AppPaths.LogDirectory));
        OpenDataCommand = new RelayCommand(() => OpenFolder(AppPaths.DataDirectory));
        OpenRepositoryCommand = new RelayCommand(
            () => Open(main.Updates.RepositoryUrl!),
            () => !string.IsNullOrWhiteSpace(main.Updates.RepositoryUrl));
    }

    public MainViewModel Main => _main;

    public UpdateService Updates => _main.Updates;

    // ------------------------------------------------------------------ General
    public bool StartWithWindows
    {
        get => _settings.General.StartWithWindows;
        set
        {
            if (Change(_settings.General.StartWithWindows, value, v => _settings.General.StartWithWindows = v))
            {
                StartupRegistration.Apply(value);
            }
        }
    }

    public bool StartMinimized
    {
        get => _settings.General.StartMinimized;
        set => Change(_settings.General.StartMinimized, value, v => _settings.General.StartMinimized = v);
    }

    public bool MinimizeToTray
    {
        get => _settings.General.MinimizeToTray;
        set => Change(_settings.General.MinimizeToTray, value, v => _settings.General.MinimizeToTray = v);
    }

    public bool CloseToTray
    {
        get => _settings.General.CloseToTray;
        set => Change(_settings.General.CloseToTray, value, v => _settings.General.CloseToTray = v);
    }

    // ------------------------------------------------------------------ Appearance
    public IReadOnlyList<PickerOption> Languages { get; } =
    [
        new("auto", "Auto (Windows)"),
        new("en", "English"),
        new("pt-PT", "Português (Portugal)"),
    ];

    public string Language
    {
        get => _settings.Language;
        set
        {
            if (Change(_settings.Language, value, v => _settings.Language = v))
            {
                Loc.Apply(value);
            }
        }
    }

    public IReadOnlyList<AccentOption> Accents { get; } =
    [
        new("#5B6CFF", "Volt"),
        new("#8B5CF6", "Violet"),
        new("#3B82F6", "Blue"),
        new("#06B6D4", "Cyan"),
        new("#10B981", "Green"),
        new("#F59E0B", "Amber"),
        new("#EF4444", "Red"),
        new("#EC4899", "Pink"),
    ];

    public string AccentColor
    {
        get => _settings.AccentColor;
        set
        {
            var normalized = value?.Trim().ToUpperInvariant() ?? AppSettings.DefaultAccent;
            if (normalized.Length == 7 && normalized[0] == '#' && Change(_settings.AccentColor, normalized, v => _settings.AccentColor = v))
            {
                ThemeService.ApplyAccent(normalized);
                _customAccent = normalized;
                OnPropertyChanged(nameof(CustomAccent));
            }
        }
    }

    /// <summary>Free hex entry; applied when it is a valid #RRGGBB.</summary>
    public string CustomAccent
    {
        get => _customAccent;
        set
        {
            _customAccent = value;
            if (value is { Length: 7 } && value[0] == '#' && int.TryParse(value[1..], System.Globalization.NumberStyles.HexNumber, null, out _))
            {
                AccentColor = value;
            }
        }
    }

    public double UiScale
    {
        get => _main.UiScale;
        set
        {
            _main.UiScale = value;
            OnPropertyChanged();
        }
    }

    public bool EnableAnimations
    {
        get => _settings.EnableAnimations;
        set => Change(_settings.EnableAnimations, value, v => _settings.EnableAnimations = v);
    }

    public IReadOnlyList<int> MeterRates { get; } = [15, 30, 60];

    public int MeterRefreshHz
    {
        get => _settings.MeterRefreshHz;
        set
        {
            if (Change(_settings.MeterRefreshHz, value, v => _settings.MeterRefreshHz = v))
            {
                _main.Mixer.SetMeterRate(value);
            }
        }
    }

    // ------------------------------------------------------------------ Overlay
    public bool OverlayEnabled
    {
        get => _settings.Overlay.Enabled;
        set => Change(_settings.Overlay.Enabled, value, v => _settings.Overlay.Enabled = v);
    }

    public IReadOnlyList<PickerOption> OverlayPositions => Enum.GetValues<OverlayPosition>()
        .Select(p => new PickerOption(p.ToString(), Loc.Get($"OverlayPos.{p}"))).ToList();

    public string OverlayPositionKey
    {
        get => _settings.Overlay.Position.ToString();
        set
        {
            if (Enum.TryParse<OverlayPosition>(value, out var p))
            {
                Change(_settings.Overlay.Position, p, v => _settings.Overlay.Position = v);
            }
        }
    }

    public IReadOnlyList<PickerOption> OverlayMonitors => Enum.GetValues<OverlayMonitor>()
        .Select(m => new PickerOption(m.ToString(), Loc.Get($"OverlayMonitor.{m}"))).ToList();

    public string OverlayMonitorKey
    {
        get => _settings.Overlay.Monitor.ToString();
        set
        {
            if (Enum.TryParse<OverlayMonitor>(value, out var m))
            {
                Change(_settings.Overlay.Monitor, m, v => _settings.Overlay.Monitor = v);
            }
        }
    }

    public double OverlayDuration
    {
        get => _settings.Overlay.DurationMs / 1000.0;
        set
        {
            if (Change(_settings.Overlay.DurationMs, (int)Math.Round(Math.Clamp(value, 0.6, 8) * 1000), v => _settings.Overlay.DurationMs = v))
            {
                OnPropertyChanged(nameof(OverlayDurationText));
            }
        }
    }

    public string OverlayDurationText => $"{_settings.Overlay.DurationMs / 1000.0:0.0} s";

    public double OverlayScale
    {
        get => _settings.Overlay.Scale;
        set
        {
            if (Change(_settings.Overlay.Scale, Math.Round(Math.Clamp(value, 0.75, 2.0), 2), v => _settings.Overlay.Scale = v))
            {
                OnPropertyChanged(nameof(OverlayScaleText));
            }
        }
    }

    public string OverlayScaleText => $"{Math.Round(_settings.Overlay.Scale * 100):0}%";

    public double OverlayOpacity
    {
        get => _settings.Overlay.Opacity;
        set
        {
            if (Change(_settings.Overlay.Opacity, Math.Round(Math.Clamp(value, 0.3, 1.0), 2), v => _settings.Overlay.Opacity = v))
            {
                OnPropertyChanged(nameof(OverlayOpacityText));
            }
        }
    }

    public string OverlayOpacityText => $"{Math.Round(_settings.Overlay.Opacity * 100):0}%";

    // ------------------------------------------------------------------ Macros
    public double DefaultVolumeStep
    {
        get => _settings.DefaultVolumeStep;
        set
        {
            if (Change(_settings.DefaultVolumeStep, (int)Math.Round(Math.Clamp(value, 1, 25)), v => _settings.DefaultVolumeStep = v))
            {
                OnPropertyChanged(nameof(DefaultVolumeStepText));
            }
        }
    }

    public string DefaultVolumeStepText => $"{_settings.DefaultVolumeStep}%";

    // ------------------------------------------------------------------ Commands
    public ICommand SelectAccentCommand { get; }

    public ICommand TestOverlayCommand { get; }

    public ICommand ExportCommand { get; }

    public ICommand ImportCommand { get; }

    public ICommand ResetCommand { get; }

    public ICommand OpenLogsCommand { get; }

    public ICommand OpenDataCommand { get; }

    public ICommand OpenRepositoryCommand { get; }

    public string Version => _main.VersionText;

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(OverlayPositions));
        OnPropertyChanged(nameof(OverlayMonitors));
        OnPropertyChanged(nameof(OverlayPositionKey));
        OnPropertyChanged(nameof(OverlayMonitorKey));
    }

    private bool Change<T>(T current, T value, Action<T> assign, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(current, value))
        {
            return false;
        }

        assign(value);
        OnPropertyChanged(name);
        _requestSave();
        return true;
    }

    private void Export()
    {
        var dialog = new SaveFileDialog { FileName = "AudioDeck-settings.json", Filter = "AudioDeck settings (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            SettingsStore.ExportTo(dialog.FileName, _settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Settings export failed", ex);
            MessageBox.Show(Loc.Get("Settings.ExportFailed"), "AudioDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Import()
    {
        var dialog = new OpenFileDialog { Filter = "AudioDeck settings (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var imported = SettingsStore.ImportFrom(dialog.FileName);
            if (MessageBox.Show(Loc.Get("Settings.ImportConfirm"), "AudioDeck", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            {
                return;
            }

            _store.Save(imported);
            _restart();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Error("Settings import failed", ex);
            MessageBox.Show(Loc.Get("Settings.ImportFailed"), "AudioDeck", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>Resets preferences; keeps macros, profiles and channel organisation.</summary>
    private void Reset()
    {
        if (MessageBox.Show(Loc.Get("Settings.ResetConfirm"), "AudioDeck", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
        {
            return;
        }

        var fresh = new AppSettings
        {
            Macros = _settings.Macros,
            Profiles = _settings.Profiles,
            ActiveProfileId = _settings.ActiveProfileId,
            Mixer = _settings.Mixer,
            Games = _settings.Games,
            DefaultsSeeded = true,
        };
        StartupRegistration.Apply(false);
        _store.Save(fresh);
        _restart();
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Open(path);
    }

    private static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warn($"Could not open {target}: {ex.Message}");
        }
    }
}
