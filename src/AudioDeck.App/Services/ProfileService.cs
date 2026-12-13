using System.Diagnostics;
using System.Windows.Threading;
using AudioDeck.App.Infrastructure;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Games;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Profiles;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.Services;

/// <summary>
/// Applies audio profiles: to running apps when activated, and to apps that start later as soon as
/// their audio session appears. Also performs automatic activation when a trigger app runs
/// (process list polled every 3 s, names only, no process access) and restores what was active before.
/// </summary>
public sealed class ProfileService : ObservableObject
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    private readonly AppSettings _settings;
    private readonly ChannelRegistry _registry;
    private readonly GameService _games;
    private readonly Action _requestSave;
    private readonly AutoProfileController _auto = new();
    private readonly DispatcherTimer _poll;
    private Dictionary<AppKey, (float Volume, bool Muted)>? _snapshot;

    public ProfileService(AppSettings settings, ChannelRegistry registry, GameService games, Action requestSave)
    {
        _settings = settings;
        _registry = registry;
        _games = games;
        _requestSave = requestSave;
        _poll = new DispatcherTimer(DispatcherPriority.Background) { Interval = PollInterval };
        _poll.Tick += (_, _) => PollProcesses();
        _registry.ChannelAdded += (_, c) => ApplyTo(c);
        _registry.ChannelsReset += (_, _) => ApplyActive();
    }

    public event EventHandler? ProfilesChanged;

    public IReadOnlyList<AudioProfile> Profiles => _settings.Profiles;

    public AudioProfile? Active => _settings.Profiles.FirstOrDefault(p => p.Id == _settings.ActiveProfileId);

    public string ActiveName => Active?.Name ?? Loc.Get("Profile.None");

    public bool HasActive => Active is not null;

    public void Start() => UpdatePolling();

    /// <summary>Activates a profile (null = none, volumes stay as they are).</summary>
    public string? Activate(Guid? profileId, bool manual = true)
    {
        var profile = profileId is { } id ? _settings.Profiles.FirstOrDefault(p => p.Id == id) : null;
        if (profileId is not null && profile is null)
        {
            return null;
        }

        _settings.ActiveProfileId = profile?.Id;
        if (manual)
        {
            _auto.OnManualActivation(profile?.Id);
        }

        Log.Info($"Profile activated: {profile?.Name ?? "(none)"}{(manual ? string.Empty : " (automatic)")}");
        ApplyActive();
        _requestSave();
        RaiseActiveChanged();
        return profile?.Name ?? Loc.Get("Profile.None");
    }

    public void ApplyActive()
    {
        if (Active is null)
        {
            return;
        }

        foreach (var channel in _registry.Channels.ToList())
        {
            ApplyTo(channel);
        }
    }

    /// <summary>Call after profiles were added, removed or edited.</summary>
    public void NotifyProfilesChanged()
    {
        if (_settings.ActiveProfileId is { } id && _settings.Profiles.All(p => p.Id != id))
        {
            _settings.ActiveProfileId = null;
        }

        _requestSave();
        UpdatePolling();
        RaiseActiveChanged();
        ProfilesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyTo(AppChannel channel)
    {
        if (Active is not { } profile)
        {
            return;
        }

        var target = ProfileResolver.Resolve(profile, channel.Key.Value, _games.IsGame(channel.Key), GameDetector.IsBrowser(channel.Key.Value), channel.IsSystemSounds);
        if (target.Volume is { } volume && VolumeMath.ToPercent(channel.Volume) != volume)
        {
            _registry.SetVolume(channel.Key, VolumeMath.FromPercent(volume));
        }

        if (target.Mute is { } mute && channel.IsMuted != mute)
        {
            _registry.SetMute(channel.Key, mute);
        }
    }

    private void UpdatePolling()
    {
        var needed = _settings.Profiles.Any(p => p.AutoActivateApps.Count > 0);
        if (needed && !_poll.IsEnabled)
        {
            _poll.Start();
            PollProcesses();
        }
        else if (!needed)
        {
            _poll.Stop();
        }
    }

    private void PollProcesses()
    {
        var running = RunningExecutables();
        var decision = _auto.Evaluate(running, _settings.Profiles, _settings.ActiveProfileId);
        switch (decision.Action)
        {
            case AutoProfileAction.Activate:
                _snapshot ??= _registry.Channels.ToDictionary(c => c.Key, c => (Volume: c.Volume, Muted: c.IsMuted));
                Activate(decision.ProfileId, manual: false);
                break;

            case AutoProfileAction.Restore when decision.RestoreProfileId is { } previous:
                _snapshot = null;
                Activate(previous, manual: false);
                break;

            case AutoProfileAction.Restore:
                _settings.ActiveProfileId = null;
                if (_snapshot is not null)
                {
                    foreach (var (key, state) in _snapshot)
                    {
                        if (_registry.Find(key) is not null)
                        {
                            _registry.SetVolume(key, state.Volume);
                            _registry.SetMute(key, state.Muted);
                        }
                    }
                }

                _snapshot = null;
                Log.Info("Automatic profile ended; previous volumes restored.");
                _requestSave();
                RaiseActiveChanged();
                break;
        }
    }

    /// <summary>Executable names ("cs2.exe") of running processes. Names only: no handles are opened.</summary>
    public static HashSet<string> RunningExecutables()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                set.Add(p.ProcessName.ToLowerInvariant() + ".exe");
            }
            catch (InvalidOperationException)
            {
                // Exited meanwhile.
            }
            finally
            {
                p.Dispose();
            }
        }

        return set;
    }

    private void RaiseActiveChanged()
    {
        OnPropertyChanged(nameof(Active));
        OnPropertyChanged(nameof(ActiveName));
        OnPropertyChanged(nameof(HasActive));
    }
}
