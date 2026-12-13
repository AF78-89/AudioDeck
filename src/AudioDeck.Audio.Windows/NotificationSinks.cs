using System.Runtime.InteropServices;
using AudioDeck.Audio.Windows.Interop;

namespace AudioDeck.Audio.Windows;

// COM callback objects. Windows calls them on its own worker threads, so each one does the
// minimum: copy the arguments and hand off to the engine, which re-posts to the audio thread.
// Calling back into Core Audio from inside a callback can deadlock, so none of them do.

[ComVisible(true)]
internal sealed class DeviceNotificationSink(Action<EDataFlow, ERole> defaultChanged, Action<string> deviceChanged)
    : IMMNotificationClient
{
    public int OnDeviceStateChanged(string deviceId, uint newState)
    {
        deviceChanged(deviceId);
        return HResult.S_OK;
    }

    public int OnDeviceAdded(string deviceId)
    {
        deviceChanged(deviceId);
        return HResult.S_OK;
    }

    public int OnDeviceRemoved(string deviceId)
    {
        deviceChanged(deviceId);
        return HResult.S_OK;
    }

    public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? defaultDeviceId)
    {
        defaultChanged(flow, role);
        return HResult.S_OK;
    }

    public int OnPropertyValueChanged(string deviceId, PropertyKey key) => HResult.S_OK;
}

[ComVisible(true)]
internal sealed class SessionCreatedSink(Action<IAudioSessionControl> created) : IAudioSessionNotification
{
    public int OnSessionCreated(IAudioSessionControl newSession)
    {
        created(newSession);
        return HResult.S_OK;
    }
}

[ComVisible(true)]
internal sealed class EndpointVolumeSink(Action<Guid, float, bool> changed) : IAudioEndpointVolumeCallback
{
    public int OnNotify(IntPtr notifyData)
    {
        if (notifyData == IntPtr.Zero)
        {
            return HResult.S_OK;
        }

        // AUDIO_VOLUME_NOTIFICATION_DATA { GUID guidEventContext; BOOL bMuted; float fMasterVolume; ... }
        var context = Marshal.PtrToStructure<Guid>(notifyData);
        var muted = Marshal.ReadInt32(notifyData, 16) != 0;
        var volume = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(notifyData, 20));
        changed(context, volume, muted);
        return HResult.S_OK;
    }
}

internal interface ISessionEventsHandler
{
    void OnVolumeChanged(SessionWrapper session, float volume, bool muted, Guid context);

    void OnStateChanged(SessionWrapper session, AudioSessionStateNative state);

    void OnDisconnected(SessionWrapper session, AudioSessionDisconnectReason reason);

    void OnMetadataChanged(SessionWrapper session);
}

[ComVisible(true)]
internal sealed class SessionEventsSink(SessionWrapper owner, ISessionEventsHandler handler) : IAudioSessionEvents
{
    public int OnDisplayNameChanged(string newDisplayName, ref Guid eventContext)
    {
        handler.OnMetadataChanged(owner);
        return HResult.S_OK;
    }

    public int OnIconPathChanged(string newIconPath, ref Guid eventContext)
    {
        handler.OnMetadataChanged(owner);
        return HResult.S_OK;
    }

    public int OnSimpleVolumeChanged(float newVolume, bool newMute, ref Guid eventContext)
    {
        handler.OnVolumeChanged(owner, newVolume, newMute, eventContext);
        return HResult.S_OK;
    }

    public int OnChannelVolumeChanged(uint channelCount, IntPtr newChannelVolumeArray, uint changedChannel, ref Guid eventContext) =>
        HResult.S_OK;

    public int OnGroupingParamChanged(ref Guid newGroupingParam, ref Guid eventContext) => HResult.S_OK;

    public int OnStateChanged(AudioSessionStateNative newState)
    {
        handler.OnStateChanged(owner, newState);
        return HResult.S_OK;
    }

    public int OnSessionDisconnected(AudioSessionDisconnectReason reason)
    {
        handler.OnDisconnected(owner, reason);
        return HResult.S_OK;
    }
}
