using AudioDeck.Core.Audio;

namespace AudioDeck.Core.Mixer;

/// <summary>
/// Turns the engine's per-session event stream into per-application channels and fans
/// channel commands back out to every session of that application.
/// Single-threaded: use only from the thread the engine raises events on (the UI thread).
/// </summary>
public sealed class ChannelRegistry : IDisposable
{
    private readonly IAudioEngine _engine;
    private readonly Dictionary<AppKey, AppChannel> _channels = new();
    private readonly Dictionary<string, AppKey> _sessionToApp = new(StringComparer.Ordinal);

    public ChannelRegistry(IAudioEngine engine)
    {
        _engine = engine;
        _engine.SessionsReset += OnSessionsReset;
        _engine.SessionAdded += OnSessionUpsert;
        _engine.SessionChanged += OnSessionUpsert;
        _engine.SessionRemoved += OnSessionRemoved;
        _engine.MasterChanged += OnMasterChanged;
    }

    /// <summary>Channels in discovery order. The UI applies its own ordering (pins, drag and drop).</summary>
    public IReadOnlyCollection<AppChannel> Channels => _channels.Values;

    public MasterInfo? Master { get; private set; }

    public event EventHandler<AppChannel>? ChannelAdded;

    public event EventHandler<AppChannel>? ChannelRemoved;

    public event EventHandler<AppChannel>? ChannelChanged;

    /// <summary>All channels were replaced; consumers should rebuild from <see cref="Channels"/>.</summary>
    public event EventHandler? ChannelsReset;

    public event EventHandler<MasterInfo?>? MasterChanged;

    public AppChannel? Find(AppKey key) => _channels.GetValueOrDefault(key);

    public void SetVolume(AppKey key, float volume)
    {
        if (!_channels.TryGetValue(key, out var channel))
        {
            return;
        }

        volume = VolumeMath.Clamp01(volume);
        foreach (var id in channel.SessionIds)
        {
            _engine.SetSessionVolume(id, volume);
        }

        channel.ApplyVolume(volume);
        ChannelChanged?.Invoke(this, channel);
    }

    public void SetMute(AppKey key, bool muted)
    {
        if (!_channels.TryGetValue(key, out var channel))
        {
            return;
        }

        foreach (var id in channel.SessionIds)
        {
            _engine.SetSessionMute(id, muted);
        }

        channel.ApplyMute(muted);
        ChannelChanged?.Invoke(this, channel);
    }

    public void SetMasterVolume(float volume)
    {
        volume = VolumeMath.Clamp01(volume);
        _engine.SetMasterVolume(volume);
        if (Master is not null)
        {
            Master = Master with { Volume = volume };
            MasterChanged?.Invoke(this, Master);
        }
    }

    public void SetMasterMute(bool muted)
    {
        _engine.SetMasterMute(muted);
        if (Master is not null)
        {
            Master = Master with { IsMuted = muted };
            MasterChanged?.Invoke(this, Master);
        }
    }

    /// <summary>Loudest raw peak (0..1) across the channel's sessions.</summary>
    public float GetPeak(AppChannel channel)
    {
        var max = 0f;
        foreach (var id in channel.SessionIds)
        {
            var p = _engine.GetSessionPeak(id);
            if (p > max)
            {
                max = p;
            }
        }

        return max;
    }

    private void OnSessionsReset(object? sender, IReadOnlyList<AudioSessionInfo> sessions)
    {
        _channels.Clear();
        _sessionToApp.Clear();
        foreach (var s in sessions)
        {
            if (s.Activity == SessionActivity.Expired)
            {
                continue;
            }

            GetOrCreate(s.App).Upsert(s);
            _sessionToApp[s.SessionId] = s.App;
        }

        ChannelsReset?.Invoke(this, EventArgs.Empty);
    }

    private void OnSessionUpsert(object? sender, AudioSessionInfo session)
    {
        if (session.Activity == SessionActivity.Expired)
        {
            OnSessionRemoved(sender, session.SessionId);
            return;
        }

        // A session never changes owner, but guard anyway: remove from the old channel first.
        if (_sessionToApp.TryGetValue(session.SessionId, out var previousApp) && previousApp != session.App)
        {
            OnSessionRemoved(sender, session.SessionId);
        }

        var isNew = !_channels.TryGetValue(session.App, out var channel);
        channel ??= GetOrCreate(session.App);
        channel.Upsert(session);
        _sessionToApp[session.SessionId] = session.App;

        if (isNew)
        {
            ChannelAdded?.Invoke(this, channel);
        }
        else
        {
            ChannelChanged?.Invoke(this, channel);
        }
    }

    private void OnSessionRemoved(object? sender, string sessionId)
    {
        if (!_sessionToApp.Remove(sessionId, out var app) ||
            !_channels.TryGetValue(app, out var channel) ||
            !channel.Remove(sessionId))
        {
            return;
        }

        if (channel.IsEmpty)
        {
            _channels.Remove(app);
            ChannelRemoved?.Invoke(this, channel);
        }
        else
        {
            ChannelChanged?.Invoke(this, channel);
        }
    }

    private void OnMasterChanged(object? sender, MasterInfo? master)
    {
        Master = master;
        MasterChanged?.Invoke(this, master);
    }

    private AppChannel GetOrCreate(AppKey key)
    {
        if (!_channels.TryGetValue(key, out var channel))
        {
            channel = new AppChannel(key);
            _channels[key] = channel;
        }

        return channel;
    }

    public void Dispose()
    {
        _engine.SessionsReset -= OnSessionsReset;
        _engine.SessionAdded -= OnSessionUpsert;
        _engine.SessionChanged -= OnSessionUpsert;
        _engine.SessionRemoved -= OnSessionRemoved;
        _engine.MasterChanged -= OnMasterChanged;
    }
}
