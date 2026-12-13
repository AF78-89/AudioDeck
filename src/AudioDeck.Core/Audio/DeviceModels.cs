namespace AudioDeck.Core.Audio;

public enum DeviceFlow
{
    Output,
    Input,
}

/// <summary>An active Windows audio endpoint.</summary>
public sealed record AudioDeviceInfo(string Id, string Name, DeviceFlow Flow, bool IsDefault, bool IsDefaultCommunications);

/// <summary>Volume/mute of the default microphone (null when there is none).</summary>
public sealed record MicrophoneInfo(string DeviceId, string DeviceName, float Volume, bool IsMuted);

/// <summary>
/// Device management (outputs and microphones). Same threading contract as <see cref="IAudioEngine"/>:
/// events on the UI synchronization context, commands never block.
/// </summary>
public interface IAudioDeviceService : IDisposable
{
    event EventHandler<IReadOnlyList<AudioDeviceInfo>>? DevicesChanged;

    event EventHandler<MicrophoneInfo?>? MicrophoneChanged;

    IReadOnlyList<AudioDeviceInfo> Devices { get; }

    MicrophoneInfo? Microphone { get; }

    /// <summary>
    /// False when changing the default device is not possible on this system. Uses the
    /// undocumented IPolicyConfig interface (as do most audio switchers): may break in a future Windows.
    /// </summary>
    bool CanSetDefault { get; }

    void Start();

    /// <summary>Makes the device the default for all roles (console, multimedia, communications).</summary>
    void SetDefaultDevice(string deviceId);

    void SetMicrophoneVolume(float volume);

    void SetMicrophoneMuted(bool muted);

    float GetMicrophonePeak();

    bool MetersEnabled { get; set; }
}

public static class DeviceCycle
{
    /// <summary>Next output device after the current default (wraps around); null if fewer than two.</summary>
    public static AudioDeviceInfo? Next(IReadOnlyList<AudioDeviceInfo> devices)
    {
        var outputs = devices.Where(d => d.Flow == DeviceFlow.Output).ToList();
        if (outputs.Count < 2)
        {
            return null;
        }

        var current = outputs.FindIndex(d => d.IsDefault);
        return outputs[(current + 1) % outputs.Count];
    }
}
