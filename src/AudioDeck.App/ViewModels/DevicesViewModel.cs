using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.App.ViewModels;

/// <summary>Audio Devices page: outputs, microphones, default device, microphone volume/mute/level.</summary>
public sealed class DevicesViewModel : ObservableObject
{
    private readonly IAudioDeviceService _devices;
    private readonly DispatcherTimer _meterTimer;
    private readonly MeterSmoother _micMeter = new();
    private readonly Stopwatch _clock = new();
    private bool _isVisible;
    private double _micLevel;
    private double _micPeak;
    private bool _updatingMic;

    public DevicesViewModel(IAudioDeviceService devices, MixerViewModel mixer)
    {
        _devices = devices;
        Mixer = mixer;
        _devices.DevicesChanged += (_, list) => Rebuild(list);
        _devices.MicrophoneChanged += (_, _) => RefreshMicrophone();
        OpenSoundSettingsCommand = new RelayCommand(() => OpenUri("ms-settings:sound"));
        OpenControlPanelCommand = new RelayCommand(() => OpenUri("mmsys.cpl"));
        ToggleMicMuteCommand = new RelayCommand(() => MicMuted = !MicMuted, () => HasMicrophone);
        _meterTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _meterTimer.Tick += (_, _) => UpdateMeter();
        Loc.LanguageChanged += (_, _) => Rebuild(_devices.Devices);
    }

    public MixerViewModel Mixer { get; }

    public ObservableCollection<DeviceItemViewModel> Outputs { get; } = [];

    public ObservableCollection<DeviceItemViewModel> Inputs { get; } = [];

    public bool CanSetDefault => _devices.CanSetDefault;

    public ICommand OpenSoundSettingsCommand { get; }

    public ICommand OpenControlPanelCommand { get; }

    public ICommand ToggleMicMuteCommand { get; }

    public bool HasMicrophone => _devices.Microphone is not null;

    public string MicName => _devices.Microphone?.DeviceName ?? Loc.Get("Devices.NoMic");

    public double MicVolume
    {
        get => (_devices.Microphone?.Volume ?? 0) * 100;
        set
        {
            if (!_updatingMic && HasMicrophone)
            {
                _devices.SetMicrophoneVolume(VolumeMath.FromPercent(value));
                OnPropertyChanged(nameof(MicVolumeText));
            }
        }
    }

    public string MicVolumeText => $"{VolumeMath.ToPercent(_devices.Microphone?.Volume ?? 0)}%";

    public bool MicMuted
    {
        get => _devices.Microphone?.IsMuted ?? false;
        set
        {
            if (!_updatingMic && HasMicrophone)
            {
                _devices.SetMicrophoneMuted(value);
            }
        }
    }

    public double MicLevel
    {
        get => _micLevel;
        private set => Set(ref _micLevel, value);
    }

    public double MicPeak
    {
        get => _micPeak;
        private set => Set(ref _micPeak, value);
    }

    /// <summary>The microphone meter only runs while this page is visible.</summary>
    public void SetVisible(bool visible)
    {
        _isVisible = visible;
        _devices.MetersEnabled = visible;
        if (visible)
        {
            _clock.Restart();
            _meterTimer.Start();
        }
        else
        {
            _meterTimer.Stop();
        }
    }

    internal void SetDefault(DeviceItemViewModel device)
    {
        _devices.SetDefaultDevice(device.Id);
        OnPropertyChanged(nameof(CanSetDefault));
    }

    private void Rebuild(IReadOnlyList<AudioDeviceInfo> list)
    {
        Outputs.Clear();
        Inputs.Clear();
        foreach (var d in list)
        {
            (d.Flow == DeviceFlow.Output ? Outputs : Inputs).Add(new DeviceItemViewModel(d, this));
        }

        OnPropertyChanged(nameof(CanSetDefault));
    }

    private void RefreshMicrophone()
    {
        _updatingMic = true;
        OnPropertyChanged(nameof(HasMicrophone));
        OnPropertyChanged(nameof(MicName));
        OnPropertyChanged(nameof(MicVolume));
        OnPropertyChanged(nameof(MicVolumeText));
        OnPropertyChanged(nameof(MicMuted));
        _updatingMic = false;
        CommandManager.InvalidateRequerySuggested();
    }

    private void UpdateMeter()
    {
        if (!_isVisible)
        {
            return;
        }

        var dt = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        var target = MicMuted ? 0 : VolumeMath.AmplitudeToMeter(_devices.GetMicrophonePeak());
        if (_micMeter.Update(target, dt))
        {
            MicLevel = _micMeter.Level;
            MicPeak = _micMeter.Peak;
        }
    }

    private static void OpenUri(string target)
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

public sealed class DeviceItemViewModel
{
    private readonly DevicesViewModel _owner;

    public DeviceItemViewModel(AudioDeviceInfo info, DevicesViewModel owner)
    {
        Info = info;
        _owner = owner;
        SetDefaultCommand = new RelayCommand(() => _owner.SetDefault(this), () => _owner.CanSetDefault && !Info.IsDefault);
    }

    public AudioDeviceInfo Info { get; }

    public string Id => Info.Id;

    public string Name => Info.Name;

    public bool IsDefault => Info.IsDefault;

    public bool IsDefaultCommunications => Info.IsDefaultCommunications && !Info.IsDefault;

    public ICommand SetDefaultCommand { get; }
}
