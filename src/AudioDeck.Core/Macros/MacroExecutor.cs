using AudioDeck.Core.Audio;

namespace AudioDeck.Core.Macros;

/// <summary>What macros can do to the audio system. Implemented by the app; faked in tests.</summary>
public interface IMixerControl
{
    /// <summary>App keys of channels with audio sessions right now.</summary>
    IReadOnlyCollection<string> LiveApps { get; }

    float? GetVolume(string app);

    bool? IsMuted(string app);

    void SetVolume(string app, float volume);

    void SetMuted(string app, bool muted);

    float? MasterVolume { get; }

    bool? MasterMuted { get; }

    void SetMasterVolume(float volume);

    void SetMasterMuted(bool muted);

    bool? MicrophoneMuted { get; }

    void SetMicrophoneMuted(bool muted);

    /// <summary>Switches to the next output device; returns its name, or null if not possible.</summary>
    string? NextOutputDevice();

    /// <summary>Returns the device name, or null if it is not available.</summary>
    string? SetOutputDevice(string deviceId);

    /// <summary>Returns the profile name, or null if it does not exist.</summary>
    string? ActivateProfile(Guid profileId);

    bool IsGame(string app);

    bool IsBrowser(string app);

    string DisplayName(string app);
}

public enum FeedbackKind
{
    Volume,
    Microphone,
    Device,
    Profile,
    MuteAll,
}

/// <summary>What the overlay shows after a macro ran (the last meaningful action wins).</summary>
public sealed record MacroFeedback(FeedbackKind Kind, string Title, string? AppKey, float? Volume, bool Muted);

/// <summary>Runs macro actions in order against an <see cref="IMixerControl"/>. Pure logic, fully tested.</summary>
public static class MacroExecutor
{
    public static MacroFeedback? Execute(MacroDefinition macro, IMixerControl mixer, string masterName, string micName, string allName)
    {
        MacroFeedback? feedback = null;
        foreach (var action in macro.Actions)
        {
            feedback = Execute(action, mixer, masterName, micName, allName) ?? feedback;
        }

        return feedback;
    }

    public static MacroFeedback? Execute(MacroAction action, IMixerControl mixer, string masterName, string micName, string allName)
    {
        switch (action.Type)
        {
            case MacroActionType.VolumeUp:
            case MacroActionType.VolumeDown:
            case MacroActionType.SetVolume:
            case MacroActionType.Mute:
            case MacroActionType.Unmute:
            case MacroActionType.ToggleMute:
                return ExecuteOnApps(action, mixer);

            case MacroActionType.MasterVolumeUp:
            case MacroActionType.MasterVolumeDown:
            case MacroActionType.SetMasterVolume:
            {
                if (mixer.MasterVolume is not { } current)
                {
                    return null;
                }

                var volume = action.Type switch
                {
                    MacroActionType.MasterVolumeUp => VolumeMath.Step(current, Math.Abs(action.Value)),
                    MacroActionType.MasterVolumeDown => VolumeMath.Step(current, -Math.Abs(action.Value)),
                    _ => VolumeMath.FromPercent(action.Value),
                };
                mixer.SetMasterVolume(volume);
                return new MacroFeedback(FeedbackKind.Volume, masterName, null, volume, mixer.MasterMuted ?? false);
            }

            case MacroActionType.ToggleMasterMute:
            {
                if (mixer.MasterMuted is not { } muted)
                {
                    return null;
                }

                mixer.SetMasterMuted(!muted);
                return new MacroFeedback(FeedbackKind.Volume, masterName, null, mixer.MasterVolume, !muted);
            }

            case MacroActionType.MuteAll:
            case MacroActionType.MuteAllExceptGame:
            case MacroActionType.UnmuteAll:
            {
                var mute = action.Type != MacroActionType.UnmuteAll;
                foreach (var app in mixer.LiveApps)
                {
                    if (action.Type == MacroActionType.MuteAllExceptGame && mixer.IsGame(app))
                    {
                        if (mixer.IsMuted(app) == true)
                        {
                            mixer.SetMuted(app, false);
                        }

                        continue;
                    }

                    mixer.SetMuted(app, mute);
                }

                return new MacroFeedback(FeedbackKind.MuteAll, allName, null, null, mute);
            }

            case MacroActionType.ToggleMicMute:
            {
                if (mixer.MicrophoneMuted is not { } muted)
                {
                    return null;
                }

                mixer.SetMicrophoneMuted(!muted);
                return new MacroFeedback(FeedbackKind.Microphone, micName, null, null, !muted);
            }

            case MacroActionType.NextOutputDevice:
                return mixer.NextOutputDevice() is { } next ? new MacroFeedback(FeedbackKind.Device, next, null, null, false) : null;

            case MacroActionType.SetOutputDevice:
                return action.Target is { Length: > 0 } id && mixer.SetOutputDevice(id) is { } name
                    ? new MacroFeedback(FeedbackKind.Device, name, null, null, false)
                    : null;

            case MacroActionType.ActivateProfile:
                return Guid.TryParse(action.Target, out var profileId) && mixer.ActivateProfile(profileId) is { } profile
                    ? new MacroFeedback(FeedbackKind.Profile, profile, null, null, false)
                    : null;

            default:
                return null;
        }
    }

    /// <summary>Resolves the target to concrete running apps ("@game", "@browser" or one app key).</summary>
    public static IReadOnlyList<string> ResolveApps(string? target, IMixerControl mixer)
    {
        if (string.IsNullOrWhiteSpace(target))
        {
            return [];
        }

        return target switch
        {
            MacroTargets.Game => mixer.LiveApps.Where(mixer.IsGame).ToList(),
            MacroTargets.Browser => mixer.LiveApps.Where(mixer.IsBrowser).ToList(),
            _ => mixer.LiveApps.Contains(target, StringComparer.OrdinalIgnoreCase) ? [target.ToLowerInvariant()] : [],
        };
    }

    private static MacroFeedback? ExecuteOnApps(MacroAction action, IMixerControl mixer)
    {
        MacroFeedback? feedback = null;
        foreach (var app in ResolveApps(action.Target, mixer))
        {
            var current = mixer.GetVolume(app) ?? 1f;
            var muted = mixer.IsMuted(app) ?? false;
            switch (action.Type)
            {
                case MacroActionType.VolumeUp:
                    current = VolumeMath.Step(current, Math.Abs(action.Value));
                    mixer.SetVolume(app, current);
                    break;
                case MacroActionType.VolumeDown:
                    current = VolumeMath.Step(current, -Math.Abs(action.Value));
                    mixer.SetVolume(app, current);
                    break;
                case MacroActionType.SetVolume:
                    current = VolumeMath.FromPercent(action.Value);
                    mixer.SetVolume(app, current);
                    break;
                case MacroActionType.Mute:
                    muted = true;
                    mixer.SetMuted(app, true);
                    break;
                case MacroActionType.Unmute:
                    muted = false;
                    mixer.SetMuted(app, false);
                    break;
                case MacroActionType.ToggleMute:
                    muted = !muted;
                    mixer.SetMuted(app, muted);
                    break;
            }

            feedback = new MacroFeedback(FeedbackKind.Volume, mixer.DisplayName(app), app, current, muted);
        }

        return feedback;
    }
}
