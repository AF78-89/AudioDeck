using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;

namespace AudioDeck.Audio.Windows;

/// <summary>
/// Owns the COM objects of one audio session. Created, used and released only on the audio
/// thread, except <see cref="Peak"/>, which the UI reads lock-free.
/// </summary>
internal sealed class SessionWrapper : IDisposable
{
    private readonly IAudioSessionControl2 _control;
    private readonly ISimpleAudioVolume _volume;
    private readonly IAudioMeterInformation? _meter;
    private SessionEventsSink? _sink;
    private float _peak;
    private bool _disposed;

    private SessionWrapper(IAudioSessionControl2 control, ISimpleAudioVolume volume, IAudioMeterInformation? meter, AudioSessionInfo info)
    {
        _control = control;
        _volume = volume;
        _meter = meter;
        Info = info;
    }

    public AudioSessionInfo Info { get; set; }

    public string Id => Info.SessionId;

    public float Peak => Volatile.Read(ref _peak);

    /// <summary>
    /// Wraps a session control. ISimpleAudioVolume and IAudioMeterInformation are obtained by
    /// QueryInterface on the session control: widely used (EarTrumpet, NAudio) but not spelled
    /// out in the docs, hence the defensive casts.
    /// Returns null for sessions that should not be shown (expired, process gone).
    /// </summary>
    public static SessionWrapper? TryCreate(IAudioSessionControl raw)
    {
        if (raw is not IAudioSessionControl2 control || raw is not ISimpleAudioVolume volume)
        {
            Release(raw);
            return null;
        }

        try
        {
            if (control.GetState(out var state) < 0 || state == AudioSessionStateNative.Expired ||
                control.GetSessionInstanceIdentifier(out var instanceId) < 0 || string.IsNullOrEmpty(instanceId))
            {
                Release(raw);
                return null;
            }

            var isSystem = control.IsSystemSoundsSession() == HResult.S_OK;
            control.GetProcessId(out var pidRaw); // AUDCLNT_S_NO_SINGLE_PROCESS is a success code.
            var pid = unchecked((int)pidRaw);

            if (!isSystem && pid > 0 && !ProcessInfo.IsRunning(pid))
            {
                Release(raw);
                return null;
            }

            control.GetSessionIdentifier(out var sessionIdentifier);
            var exePath = isSystem ? null : ProcessInfo.TryGetImagePath(pid) ?? AppIdentity.ExtractExecutablePath(sessionIdentifier);
            var app = isSystem ? AppKey.SystemSounds : AppIdentity.FromExecutablePath(exePath);

            var info = new AudioSessionInfo(
                SessionId: instanceId,
                App: app,
                ProcessId: pid,
                DisplayName: string.Empty,
                ExecutablePath: exePath is not null && !exePath.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase) ? exePath : null,
                IconPath: null,
                Volume: 1f,
                IsMuted: false,
                Activity: Map(state),
                IsSystemSounds: isSystem);

            var wrapper = new SessionWrapper(control, volume, raw as IAudioMeterInformation, info);
            wrapper.RefreshMetadata();
            wrapper.RefreshVolume();
            return wrapper;
        }
        catch (COMException ex)
        {
            Log.Warn($"Skipping session that failed to initialise: 0x{ex.HResult:X8}");
            Release(raw);
            return null;
        }
    }

    public void Register(ISessionEventsHandler handler)
    {
        _sink = new SessionEventsSink(this, handler);
        var hr = _control.RegisterAudioSessionNotification(_sink);
        if (hr < 0)
        {
            Log.Warn($"RegisterAudioSessionNotification failed for {Info.App}: 0x{hr:X8}");
            _sink = null;
        }
    }

    public void RefreshMetadata()
    {
        _control.GetDisplayName(out var rawName);
        _control.GetIconPath(out var iconPath);
        var sessionName = ProcessInfo.ResolveIndirectString(rawName);
        var (description, product) = ProcessInfo.GetVersionStrings(Info.ExecutablePath);
        Info = Info with
        {
            DisplayName = AppIdentity.ResolveDisplayName(Info.App, sessionName, description, product),
            IconPath = string.IsNullOrWhiteSpace(iconPath) ? null : iconPath,
        };
    }

    public void RefreshVolume()
    {
        if (_volume.GetMasterVolume(out var level) >= 0 && _volume.GetMute(out var muted) >= 0)
        {
            Info = Info with { Volume = VolumeMath.Clamp01(level), IsMuted = muted };
        }
    }

    public int SetVolume(float volume, Guid context) => _volume.SetMasterVolume(VolumeMath.Clamp01(volume), ref context);

    public int SetMute(bool muted, Guid context) => _volume.SetMute(muted, ref context);

    /// <summary>Polls the peak meter. Returns the HRESULT so the engine can detect a lost device.</summary>
    public int PollPeak()
    {
        if (_meter is null || Info.Activity != SessionActivity.Active)
        {
            Volatile.Write(ref _peak, 0f);
            return HResult.S_OK;
        }

        var hr = _meter.GetPeakValue(out var peak);
        Volatile.Write(ref _peak, hr >= 0 ? peak : 0f);
        return hr;
    }

    public static SessionActivity Map(AudioSessionStateNative state) => state switch
    {
        AudioSessionStateNative.Active => SessionActivity.Active,
        AudioSessionStateNative.Expired => SessionActivity.Expired,
        _ => SessionActivity.Inactive,
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_sink is not null)
        {
            try
            {
                _control.UnregisterAudioSessionNotification(_sink);
            }
            catch (COMException)
            {
                // Session already gone with the audio service.
            }
        }

        Release(_control);
    }

    /// <summary>
    /// Decrements the RCW once. Windows may hand us the same session object twice (enumeration racing
    /// a notification); both deliveries share one RCW, so each must release exactly once.
    /// FinalReleaseComObject here would break the surviving wrapper.
    /// </summary>
    private static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.ReleaseComObject(comObject);
        }
    }
}
