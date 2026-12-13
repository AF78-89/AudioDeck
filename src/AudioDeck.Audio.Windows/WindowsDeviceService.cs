using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.Audio.Windows;

/// <summary>
/// Output/input device list, default-device switching and default-microphone volume/mute/meter.
/// Same design as <see cref="WindowsAudioEngine"/>: one MTA thread, notifications instead of polling
/// (only the microphone meter is polled, and only while <see cref="MetersEnabled"/>).
/// </summary>
public sealed class WindowsDeviceService : IAudioDeviceService
{
    private static readonly Guid EventContext = new("2E6E4C8B-8E0B-4E59-9C47-4155444D4943");
    private static readonly TimeSpan RefreshDebounce = TimeSpan.FromMilliseconds(300);

    private readonly SynchronizationContext _ui;
    private readonly AudioThread _thread;

    // audio-thread state
    private IMMDeviceEnumerator? _enumerator;
    private DeviceNotificationSink? _deviceSink;
    private IMMDevice? _micDevice;
    private IAudioEndpointVolume? _micVolume;
    private EndpointVolumeSink? _micSink;
    private IAudioMeterInformation? _micMeter;
    private MicrophoneInfo? _micState;
    private bool _refreshScheduled;
    private volatile bool _cannotSetDefault;
    private List<AudioDeviceInfo> _devices = [];

    // cross-thread
    private float _micPeak;
    private volatile bool _metersEnabled;
    private bool _disposed;

    public WindowsDeviceService(SynchronizationContext uiContext)
    {
        _ui = uiContext;
        _thread = new AudioThread(Tick, () => _metersEnabled ? 33 : 2000);
    }

    public event EventHandler<IReadOnlyList<AudioDeviceInfo>>? DevicesChanged;

    public event EventHandler<MicrophoneInfo?>? MicrophoneChanged;

    public IReadOnlyList<AudioDeviceInfo> Devices { get; private set; } = [];

    public MicrophoneInfo? Microphone { get; private set; }

    public bool CanSetDefault => !_cannotSetDefault;

    public bool MetersEnabled
    {
        get => _metersEnabled;
        set => _metersEnabled = value;
    }

    public void Start() => _thread.Post(Initialize);

    public void SetDefaultDevice(string deviceId) =>
        _thread.Post(() =>
        {
            IPolicyConfig? policy = null;
            try
            {
                policy = (IPolicyConfig)new PolicyConfigClient();
                foreach (var role in new[] { ERole.Console, ERole.Multimedia, ERole.Communications })
                {
                    HResult.Check(policy.SetDefaultEndpoint(deviceId, role));
                }

                Log.Info("Default audio device changed.");
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                // Undocumented interface missing or changed on this Windows build.
                Log.Warn($"Changing the default device is not supported here: {ex.Message}");
                _cannotSetDefault = true;
                PostDevices();
            }
            finally
            {
                CoreAudioUtil.Release(ref policy);
            }
        });

    public void SetMicrophoneVolume(float volume) =>
        _thread.Post(() =>
        {
            if (_micVolume is null || _micState is null)
            {
                return;
            }

            var ctx = EventContext;
            var v = VolumeMath.Clamp01(volume);
            if (_micVolume.SetMasterVolumeLevelScalar(v, ref ctx) >= 0)
            {
                _micState = _micState with { Volume = v };
            }
        });

    public void SetMicrophoneMuted(bool muted) =>
        _thread.Post(() =>
        {
            if (_micVolume is null || _micState is null)
            {
                return;
            }

            var ctx = EventContext;
            if (_micVolume.SetMute(muted, ref ctx) >= 0)
            {
                _micState = _micState with { IsMuted = muted };
                PostMicrophone(); // mute comes from macros/tray too: always echo so every view updates
            }
        });

    public float GetMicrophonePeak() => Volatile.Read(ref _micPeak);

    private void Initialize()
    {
        try
        {
            _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            _deviceSink = new DeviceNotificationSink((_, _) => _thread.Post(ScheduleRefresh), _ => _thread.Post(ScheduleRefresh));
            HResult.Check(_enumerator.RegisterEndpointNotificationCallback(_deviceSink));
            Refresh();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Error("Device service initialisation failed", ex);
        }
    }

    private void ScheduleRefresh()
    {
        if (_refreshScheduled || _disposed)
        {
            return;
        }

        _refreshScheduled = true;
        _thread.PostDelayed(RefreshDebounce, () =>
        {
            _refreshScheduled = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        if (_enumerator is null)
        {
            return;
        }

        var list = new List<AudioDeviceInfo>();
        foreach (var flow in new[] { EDataFlow.Render, EDataFlow.Capture })
        {
            var defaultId = DefaultId(flow, ERole.Multimedia);
            var commsId = DefaultId(flow, ERole.Communications);
            if (_enumerator.EnumAudioEndpoints(flow, DeviceState.Active, out var collection) < 0 || collection is null)
            {
                continue;
            }

            try
            {
                collection.GetCount(out var count);
                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out var device) < 0 || device is null)
                    {
                        continue;
                    }

                    try
                    {
                        device.GetId(out var id);
                        var name = CoreAudioUtil.ReadFriendlyName(device) ?? id;
                        list.Add(new AudioDeviceInfo(id, name, flow == EDataFlow.Render ? DeviceFlow.Output : DeviceFlow.Input, id == defaultId, id == commsId));
                    }
                    finally
                    {
                        Marshal.FinalReleaseComObject(device);
                    }
                }
            }
            finally
            {
                Marshal.FinalReleaseComObject(collection);
            }
        }

        _devices = list;
        PostDevices();
        AttachMicrophone();
    }

    private string? DefaultId(EDataFlow flow, ERole role)
    {
        if (_enumerator!.GetDefaultAudioEndpoint(flow, role, out var device) < 0 || device is null)
        {
            return null;
        }

        try
        {
            device.GetId(out var id);
            return id;
        }
        finally
        {
            Marshal.FinalReleaseComObject(device);
        }
    }

    private void AttachMicrophone()
    {
        DetachMicrophone();
        if (_enumerator!.GetDefaultAudioEndpoint(EDataFlow.Capture, ERole.Communications, out var device) < 0 || device is null)
        {
            _micState = null;
            PostMicrophone();
            return;
        }

        try
        {
            _micDevice = device;
            device.GetId(out var id);
            var name = CoreAudioUtil.ReadFriendlyName(device) ?? "Microphone";
            _micVolume = (IAudioEndpointVolume)CoreAudioUtil.Activate(device, Iids.IAudioEndpointVolume);
            _micSink = new EndpointVolumeSink(OnMicNotify);
            HResult.Check(_micVolume.RegisterControlChangeNotify(_micSink));
            _micMeter = (IAudioMeterInformation)CoreAudioUtil.Activate(device, Iids.IAudioMeterInformation);
            _micVolume.GetMasterVolumeLevelScalar(out var volume);
            _micVolume.GetMute(out var muted);
            _micState = new MicrophoneInfo(id, name, VolumeMath.Clamp01(volume), muted);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Warn($"Microphone unavailable: {ex.Message}");
            DetachMicrophone();
            _micState = null;
        }

        PostMicrophone();
    }

    private void DetachMicrophone()
    {
        if (_micVolume is not null && _micSink is not null)
        {
            try
            {
                _micVolume.UnregisterControlChangeNotify(_micSink);
            }
            catch (COMException)
            {
                // Device already gone.
            }
        }

        _micSink = null;
        CoreAudioUtil.Release(ref _micVolume);
        CoreAudioUtil.Release(ref _micMeter);
        CoreAudioUtil.Release(ref _micDevice);
        Volatile.Write(ref _micPeak, 0f);
    }

    private void OnMicNotify(Guid context, float volume, bool muted)
    {
        if (context == EventContext)
        {
            return;
        }

        _thread.Post(() =>
        {
            if (_micState is null)
            {
                return;
            }

            _micState = _micState with { Volume = VolumeMath.Clamp01(volume), IsMuted = muted };
            PostMicrophone();
        });
    }

    private void Tick()
    {
        if (_metersEnabled && _micMeter is not null)
        {
            Volatile.Write(ref _micPeak, _micMeter.GetPeakValue(out var peak) >= 0 ? peak : 0f);
        }
    }

    private void PostDevices()
    {
        var snapshot = _devices;
        _ui.Post(
            _ =>
            {
                Devices = snapshot;
                DevicesChanged?.Invoke(this, snapshot);
            },
            null);
    }

    private void PostMicrophone()
    {
        var mic = _micState;
        _ui.Post(
            _ =>
            {
                Microphone = mic;
                MicrophoneChanged?.Invoke(this, mic);
            },
            null);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _thread.Stop(
            () =>
            {
                DetachMicrophone();
                if (_enumerator is not null && _deviceSink is not null)
                {
                    try
                    {
                        _enumerator.UnregisterEndpointNotificationCallback(_deviceSink);
                    }
                    catch (COMException)
                    {
                        // Ignore on shutdown.
                    }
                }

                CoreAudioUtil.Release(ref _enumerator);
            },
            TimeSpan.FromSeconds(2));
        _thread.Dispose();
    }
}
