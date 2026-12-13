using AudioDeck.Core.Audio;
using AudioDeck.Core.Games;
using AudioDeck.Core.Macros;
using AudioDeck.Core.Mixer;

namespace AudioDeck.App.Services;

/// <summary>Bridges macros (Core) to the real mixer, devices and profiles.</summary>
public sealed class MixerControl : IMixerControl
{
    private readonly ChannelRegistry _registry;
    private readonly IAudioDeviceService _devices;
    private readonly ProfileService _profiles;
    private readonly GameService _games;

    public MixerControl(ChannelRegistry registry, IAudioDeviceService devices, ProfileService profiles, GameService games)
    {
        _registry = registry;
        _devices = devices;
        _profiles = profiles;
        _games = games;
    }

    public IReadOnlyCollection<string> LiveApps => _registry.Channels.Select(c => c.Key.Value).ToList();

    public float? MasterVolume => _registry.Master?.Volume;

    public bool? MasterMuted => _registry.Master?.IsMuted;

    public bool? MicrophoneMuted => _devices.Microphone?.IsMuted;

    public float? GetVolume(string app) => _registry.Find(new AppKey(app))?.Volume;

    public bool? IsMuted(string app) => _registry.Find(new AppKey(app))?.IsMuted;

    public void SetVolume(string app, float volume) => _registry.SetVolume(new AppKey(app), volume);

    public void SetMuted(string app, bool muted) => _registry.SetMute(new AppKey(app), muted);

    public void SetMasterVolume(float volume) => _registry.SetMasterVolume(volume);

    public void SetMasterMuted(bool muted) => _registry.SetMasterMute(muted);

    public void SetMicrophoneMuted(bool muted) => _devices.SetMicrophoneMuted(muted);

    public string? NextOutputDevice()
    {
        if (!_devices.CanSetDefault || DeviceCycle.Next(_devices.Devices) is not { } next)
        {
            return null;
        }

        _devices.SetDefaultDevice(next.Id);
        return next.Name;
    }

    public string? SetOutputDevice(string deviceId)
    {
        var device = _devices.Devices.FirstOrDefault(d => d.Id == deviceId);
        if (device is null || !_devices.CanSetDefault)
        {
            return null;
        }

        _devices.SetDefaultDevice(device.Id);
        return device.Name;
    }

    public string? ActivateProfile(Guid profileId) => _profiles.Activate(profileId);

    public bool IsGame(string app) => _games.IsGame(app);

    public bool IsBrowser(string app) => GameDetector.IsBrowser(app);

    public string DisplayName(string app) => _registry.Find(new AppKey(app)) is { } c
        ? (c.IsSystemSounds ? Loc.Get("Channel.SystemSounds") : c.DisplayName)
        : app;
}
