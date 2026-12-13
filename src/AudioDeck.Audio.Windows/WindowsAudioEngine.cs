using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.Audio.Windows;

/// <summary>
/// <see cref="IAudioEngine"/> on top of Windows Core Audio for the default render device.
///
/// Design:
/// - All COM work happens on one MTA <see cref="AudioThread"/>.
/// - Change detection is notification-based (device, session, endpoint and per-session volume
///   callbacks). Only peak meters are polled, and only while <see cref="MetersEnabled"/>.
/// - Every change we make carries <see cref="EventContext"/>; callbacks bearing it are ignored,
///   so dragging a slider never fights with its own echo.
/// - Device loss, audio-service restarts and resume from sleep are handled by re-attaching
///   with exponential back-off.
/// </summary>
public sealed class WindowsAudioEngine : IAudioEngine, ISessionEventsHandler
{
    /// <summary>Identifies changes made by AudioDeck itself.</summary>
    private static readonly Guid EventContext = new("2E6E4C8B-8E0B-4E59-9C47-41554449304B");

    private static readonly TimeSpan ReattachDebounce = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan HousekeepingInterval = TimeSpan.FromSeconds(2);

    private readonly SynchronizationContext _ui;
    private readonly AudioThread _thread;

    // ---- audio-thread state -------------------------------------------------------------
    private readonly Dictionary<string, SessionWrapper> _sessions = new(StringComparer.Ordinal);
    private IMMDeviceEnumerator? _enumerator;
    private DeviceNotificationSink? _deviceSink;
    private IMMDevice? _device;
    private string? _deviceId;
    private string _deviceName = string.Empty;
    private IAudioSessionManager2? _sessionManager;
    private SessionCreatedSink? _sessionSink;
    private IAudioEndpointVolume? _endpointVolume;
    private EndpointVolumeSink? _endpointSink;
    private IAudioMeterInformation? _endpointMeter;
    private MasterInfo? _master;
    private bool _reattachScheduled;
    private int _failureCount;
    private long _nextHousekeeping;

    // ---- cross-thread state ------------------------------------------------------------
    private readonly ConcurrentDictionary<string, SessionWrapper> _peakIndex = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, float> _pendingVolumes = new(StringComparer.Ordinal);
    private const int NoPendingMaster = -1; // NaN bit pattern, never a valid clamped volume.
    private int _pendingMasterBits = NoPendingMaster;
    private int _volumeFlushQueued;
    private float _masterPeak;
    private volatile AudioEngineStatus _status = AudioEngineStatus.Stopped;
    private volatile bool _metersEnabled = true;
    private volatile int _meterIntervalMs = 33;
    private bool _disposed;

    public WindowsAudioEngine(SynchronizationContext uiContext)
    {
        _ui = uiContext ?? throw new ArgumentNullException(nameof(uiContext));
        _thread = new AudioThread(Tick, () => _metersEnabled ? _meterIntervalMs : (int)HousekeepingInterval.TotalMilliseconds);
    }

    public AudioEngineStatus Status => _status;

    public bool MetersEnabled
    {
        get => _metersEnabled;
        set => _metersEnabled = value;
    }

    public int MeterIntervalMs
    {
        get => _meterIntervalMs;
        set => _meterIntervalMs = Math.Clamp(value, 16, 100);
    }

    public event EventHandler<AudioEngineStatus>? StatusChanged;

    public event EventHandler<IReadOnlyList<AudioSessionInfo>>? SessionsReset;

    public event EventHandler<AudioSessionInfo>? SessionAdded;

    public event EventHandler<string>? SessionRemoved;

    public event EventHandler<AudioSessionInfo>? SessionChanged;

    public event EventHandler<MasterInfo?>? MasterChanged;

    // =====================================================================================
    // Public commands (any thread → audio thread)
    // =====================================================================================

    public void Start()
    {
        SetStatus(AudioEngineStatus.Starting);
        _thread.Post(Initialize);
    }

    public void Restart()
    {
        SetStatus(AudioEngineStatus.Starting);
        _thread.Post(() =>
        {
            Teardown(releaseEnumerator: true);
            Initialize();
        });
    }

    public void SetSessionVolume(string sessionId, float volume)
    {
        // Coalesce: a slider drag produces many values, only the latest matters.
        _pendingVolumes[sessionId] = VolumeMath.Clamp01(volume);
        QueueVolumeFlush();
    }

    public void SetSessionMute(string sessionId, bool muted) =>
        _thread.Post(() =>
        {
            if (_sessions.TryGetValue(sessionId, out var s))
            {
                HandleResult(s.SetMute(muted, EventContext));
                s.Info = s.Info with { IsMuted = muted };
            }
        });

    public void SetMasterVolume(float volume)
    {
        Interlocked.Exchange(ref _pendingMasterBits, BitConverter.SingleToInt32Bits(VolumeMath.Clamp01(volume)));
        QueueVolumeFlush();
    }

    public void SetMasterMute(bool muted) =>
        _thread.Post(() =>
        {
            if (_endpointVolume is null)
            {
                return;
            }

            var ctx = EventContext;
            HandleResult(_endpointVolume.SetMute(muted, ref ctx));
            if (_master is not null)
            {
                _master = _master with { IsMuted = muted };
            }
        });

    public float GetSessionPeak(string sessionId) =>
        _peakIndex.TryGetValue(sessionId, out var s) ? s.Peak : 0f;

    public float GetMasterPeak() => Volatile.Read(ref _masterPeak);

    // =====================================================================================
    // Audio thread
    // =====================================================================================

    private void Initialize()
    {
        try
        {
            if (_enumerator is null)
            {
                _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
                _deviceSink = new DeviceNotificationSink(OnDefaultDeviceChanged, OnDeviceChanged);
                HResult.Check(_enumerator.RegisterEndpointNotificationCallback(_deviceSink));
            }

            AttachDefaultDevice();
            _failureCount = 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidOperationException)
        {
            Log.Error("Audio engine initialisation failed", ex);
            Teardown(releaseEnumerator: true);
            SetStatus(AudioEngineStatus.Faulted);
            PostToUi(() => SessionsReset?.Invoke(this, []));
            ScheduleRetry();
        }
    }

    private void AttachDefaultDevice()
    {
        var hr = _enumerator!.GetDefaultAudioEndpoint(EDataFlow.Render, ERole.Multimedia, out var device);
        if (hr == HResult.E_NOTFOUND || device is null)
        {
            Log.Warn("No default output device.");
            _master = null;
            PostToUi(() =>
            {
                SessionsReset?.Invoke(this, []);
                MasterChanged?.Invoke(this, null);
            });
            SetStatus(AudioEngineStatus.NoOutputDevice);
            return;
        }

        HResult.Check(hr);
        _device = device;
        HResult.Check(device.GetId(out var id));
        _deviceId = id;
        _deviceName = ReadFriendlyName(device) ?? "Output";

        // Master volume + meter.
        _endpointVolume = (IAudioEndpointVolume)Activate(device, Iids.IAudioEndpointVolume);
        _endpointSink = new EndpointVolumeSink(OnEndpointVolumeNotify);
        HResult.Check(_endpointVolume.RegisterControlChangeNotify(_endpointSink));
        _endpointMeter = (IAudioMeterInformation)Activate(device, Iids.IAudioMeterInformation);

        HResult.Check(_endpointVolume.GetMasterVolumeLevelScalar(out var masterVolume));
        HResult.Check(_endpointVolume.GetMute(out var masterMuted));
        _master = new MasterInfo(id, _deviceName, VolumeMath.Clamp01(masterVolume), masterMuted);

        // Sessions: register first, then enumerate (enumerating is what arms the notifications).
        _sessionManager = (IAudioSessionManager2)Activate(device, Iids.IAudioSessionManager2);
        _sessionSink = new SessionCreatedSink(OnSessionCreated);
        HResult.Check(_sessionManager.RegisterSessionNotification(_sessionSink));
        HResult.Check(_sessionManager.GetSessionEnumerator(out var sessionEnum));
        try
        {
            HResult.Check(sessionEnum.GetCount(out var count));
            for (var i = 0; i < count; i++)
            {
                if (sessionEnum.GetSession(i, out var control) >= 0 && control is not null)
                {
                    AddSession(control, notify: false);
                }
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(sessionEnum);
        }

        var snapshot = _sessions.Values.Select(s => s.Info).ToList();
        var master = _master;
        PostToUi(() =>
        {
            MasterChanged?.Invoke(this, master);
            SessionsReset?.Invoke(this, snapshot);
        });

        Log.Info($"Attached to '{_deviceName}' with {snapshot.Count} session(s).");
        SetStatus(AudioEngineStatus.Running);
    }

    private void AddSession(IAudioSessionControl control, bool notify)
    {
        var wrapper = SessionWrapper.TryCreate(control);
        if (wrapper is null)
        {
            return;
        }

        // Windows can report the same session twice (enumeration racing a notification).
        if (_sessions.ContainsKey(wrapper.Id))
        {
            wrapper.Dispose();
            return;
        }

        wrapper.Register(this);
        _sessions[wrapper.Id] = wrapper;
        _peakIndex[wrapper.Id] = wrapper;

        if (notify)
        {
            var info = wrapper.Info;
            PostToUi(() => SessionAdded?.Invoke(this, info));
        }
    }

    private void RemoveSession(string id)
    {
        if (!_sessions.Remove(id, out var wrapper))
        {
            return;
        }

        _peakIndex.TryRemove(id, out _);
        wrapper.Dispose();
        PostToUi(() => SessionRemoved?.Invoke(this, id));
    }

    private void Teardown(bool releaseEnumerator)
    {
        foreach (var s in _sessions.Values)
        {
            s.Dispose();
        }

        _sessions.Clear();
        _peakIndex.Clear();
        Volatile.Write(ref _masterPeak, 0f);

        TryCom(() =>
        {
            if (_sessionManager is not null && _sessionSink is not null)
            {
                _sessionManager.UnregisterSessionNotification(_sessionSink);
            }
        });
        TryCom(() =>
        {
            if (_endpointVolume is not null && _endpointSink is not null)
            {
                _endpointVolume.UnregisterControlChangeNotify(_endpointSink);
            }
        });

        Release(ref _sessionManager);
        Release(ref _endpointVolume);
        Release(ref _endpointMeter);
        Release(ref _device);
        _sessionSink = null;
        _endpointSink = null;
        _deviceId = null;

        if (releaseEnumerator)
        {
            TryCom(() =>
            {
                if (_enumerator is not null && _deviceSink is not null)
                {
                    _enumerator.UnregisterEndpointNotificationCallback(_deviceSink);
                }
            });
            Release(ref _enumerator);
            _deviceSink = null;
        }
    }

    private void Reattach()
    {
        _reattachScheduled = false;
        if (_disposed)
        {
            return;
        }

        Log.Info("Re-attaching to the default output device.");
        Teardown(releaseEnumerator: false);
        if (_enumerator is null)
        {
            Initialize();
            return;
        }

        try
        {
            AttachDefaultDevice();
            _failureCount = 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Error("Re-attach failed", ex);
            Teardown(releaseEnumerator: true);
            SetStatus(AudioEngineStatus.Faulted);
            PostToUi(() => SessionsReset?.Invoke(this, []));
            ScheduleRetry();
        }
    }

    private void ScheduleReattach()
    {
        if (_reattachScheduled || _disposed)
        {
            return;
        }

        _reattachScheduled = true;
        _thread.PostDelayed(ReattachDebounce, Reattach);
    }

    private void ScheduleRetry()
    {
        _failureCount++;
        var delay = TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, Math.Min(_failureCount, 5))));
        Log.Info($"Retrying audio engine in {delay.TotalSeconds:0}s (attempt {_failureCount}).");
        _thread.PostDelayed(delay, () =>
        {
            if (!_disposed && _status == AudioEngineStatus.Faulted)
            {
                Initialize();
            }
        });
    }

    /// <summary>Periodic work: meters (fast) and dead-process cleanup (every 2 s).</summary>
    private void Tick()
    {
        if (_metersEnabled)
        {
            foreach (var s in _sessions.Values)
            {
                HandleResult(s.PollPeak());
            }

            if (_endpointMeter is not null)
            {
                var hr = _endpointMeter.GetPeakValue(out var peak);
                Volatile.Write(ref _masterPeak, hr >= 0 ? peak : 0f);
                HandleResult(hr);
            }
        }

        var now = Environment.TickCount64;
        if (now >= _nextHousekeeping)
        {
            _nextHousekeeping = now + (long)HousekeepingInterval.TotalMilliseconds;

            // Sessions of exited processes can linger as "inactive"; hide them like Windows does.
            foreach (var s in _sessions.Values.Where(s => !s.Info.IsSystemSounds && s.Info.Activity != SessionActivity.Active).ToList())
            {
                if (!ProcessInfo.IsRunning(s.Info.ProcessId))
                {
                    RemoveSession(s.Id);
                }
            }
        }
    }

    private void QueueVolumeFlush()
    {
        if (Interlocked.Exchange(ref _volumeFlushQueued, 1) == 0)
        {
            _thread.Post(FlushVolumes);
        }
    }

    private void FlushVolumes()
    {
        Volatile.Write(ref _volumeFlushQueued, 0);

        foreach (var id in _pendingVolumes.Keys)
        {
            if (_pendingVolumes.TryRemove(id, out var volume) && _sessions.TryGetValue(id, out var s))
            {
                HandleResult(s.SetVolume(volume, EventContext));
                s.Info = s.Info with { Volume = volume };
            }
        }

        var masterBits = Interlocked.Exchange(ref _pendingMasterBits, NoPendingMaster);
        if (masterBits != NoPendingMaster && _endpointVolume is not null)
        {
            var mv = BitConverter.Int32BitsToSingle(masterBits);
            var ctx = EventContext;
            HandleResult(_endpointVolume.SetMasterVolumeLevelScalar(mv, ref ctx));
            if (_master is not null)
            {
                _master = _master with { Volume = mv };
            }
        }
    }

    private void HandleResult(int hr)
    {
        if (hr >= 0)
        {
            return;
        }

        if (HResult.IsDeviceLost(hr))
        {
            ScheduleReattach();
        }
        else
        {
            Log.Warn($"Core Audio call failed: 0x{hr:X8}");
        }
    }

    // =====================================================================================
    // COM callbacks (Windows worker threads → audio thread)
    // =====================================================================================

    private void OnDefaultDeviceChanged(EDataFlow flow, ERole role)
    {
        if (flow == EDataFlow.Render && role == ERole.Multimedia)
        {
            _thread.Post(ScheduleReattach);
        }
    }

    private void OnDeviceChanged(string deviceId) =>
        _thread.Post(() =>
        {
            // Our device was disabled/unplugged, or a device appeared while we had none.
            if (deviceId == _deviceId || _status == AudioEngineStatus.NoOutputDevice)
            {
                ScheduleReattach();
            }
        });

    private void OnSessionCreated(IAudioSessionControl control) =>
        _thread.Post(() => AddSession(control, notify: true));

    private void OnEndpointVolumeNotify(Guid context, float volume, bool muted)
    {
        if (context == EventContext)
        {
            return;
        }

        _thread.Post(() =>
        {
            if (_master is null)
            {
                return;
            }

            _master = _master with { Volume = VolumeMath.Clamp01(volume), IsMuted = muted };
            var m = _master;
            PostToUi(() => MasterChanged?.Invoke(this, m));
        });
    }

    void ISessionEventsHandler.OnVolumeChanged(SessionWrapper session, float volume, bool muted, Guid context)
    {
        if (context == EventContext)
        {
            return;
        }

        _thread.Post(() =>
        {
            if (!_sessions.ContainsKey(session.Id))
            {
                return;
            }

            session.Info = session.Info with { Volume = VolumeMath.Clamp01(volume), IsMuted = muted };
            var info = session.Info;
            PostToUi(() => SessionChanged?.Invoke(this, info));
        });
    }

    void ISessionEventsHandler.OnStateChanged(SessionWrapper session, AudioSessionStateNative state) =>
        _thread.Post(() =>
        {
            if (!_sessions.ContainsKey(session.Id))
            {
                return;
            }

            if (state == AudioSessionStateNative.Expired)
            {
                RemoveSession(session.Id);
                return;
            }

            session.Info = session.Info with { Activity = SessionWrapper.Map(state) };
            var info = session.Info;
            PostToUi(() => SessionChanged?.Invoke(this, info));
        });

    void ISessionEventsHandler.OnDisconnected(SessionWrapper session, AudioSessionDisconnectReason reason) =>
        _thread.Post(() =>
        {
            RemoveSession(session.Id);
            if (reason is AudioSessionDisconnectReason.DeviceRemoval or AudioSessionDisconnectReason.ServerShutdown)
            {
                ScheduleReattach();
            }
        });

    void ISessionEventsHandler.OnMetadataChanged(SessionWrapper session) =>
        _thread.Post(() =>
        {
            if (!_sessions.ContainsKey(session.Id))
            {
                return;
            }

            try
            {
                session.RefreshMetadata();
            }
            catch (COMException)
            {
                return;
            }

            var info = session.Info;
            PostToUi(() => SessionChanged?.Invoke(this, info));
        });

    // =====================================================================================
    // Helpers
    // =====================================================================================

    private static object Activate(IMMDevice device, Guid iid)
    {
        HResult.Check(device.Activate(ref iid, ClsCtx.All, IntPtr.Zero, out var instance));
        return instance;
    }

    private static string? ReadFriendlyName(IMMDevice device)
    {
        if (device.OpenPropertyStore(0 /* STGM_READ */, out var store) < 0)
        {
            return null;
        }

        try
        {
            var key = PropertyKey.DeviceFriendlyName;
            if (store.GetValue(ref key, out var value) < 0)
            {
                return null;
            }

            try
            {
                return value.VarType == PropVariant.VT_LPWSTR ? Marshal.PtrToStringUni(value.Value) : null;
            }
            finally
            {
                _ = NativeMethods.PropVariantClear(ref value);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(store);
        }
    }

    private static void Release<T>(ref T? comObject)
        where T : class
    {
        var obj = comObject;
        comObject = null;
        if (obj is not null && Marshal.IsComObject(obj))
        {
            Marshal.FinalReleaseComObject(obj);
        }
    }

    private static void TryCom(Action action)
    {
        try
        {
            action();
        }
        catch (COMException ex)
        {
            Log.Warn($"COM cleanup call failed: 0x{ex.HResult:X8}");
        }
    }

    private void SetStatus(AudioEngineStatus status)
    {
        if (_status == status)
        {
            return;
        }

        _status = status;
        PostToUi(() => StatusChanged?.Invoke(this, status));
    }

    private void PostToUi(Action action) =>
        _ui.Post(
            static state =>
            {
                try
                {
                    ((Action)state!)();
                }
                catch (Exception ex)
                {
                    Log.Error("UI handler for audio event failed", ex);
                }
            },
            action);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _thread.Stop(() => Teardown(releaseEnumerator: true), TimeSpan.FromSeconds(2));
        _thread.Dispose();
        _status = AudioEngineStatus.Stopped;
    }
}
