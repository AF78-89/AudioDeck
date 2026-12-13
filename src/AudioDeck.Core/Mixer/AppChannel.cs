using AudioDeck.Core.Audio;

namespace AudioDeck.Core.Mixer;

/// <summary>
/// One mixer channel = one application, which may own several Windows audio sessions
/// (multi-process browsers, apps that open one session per output stream, helper processes).
/// Mutated only by <see cref="ChannelRegistry"/> on the UI thread.
/// </summary>
public sealed class AppChannel
{
    private readonly Dictionary<string, AudioSessionInfo> _sessions = new(StringComparer.Ordinal);

    internal AppChannel(AppKey key) => Key = key;

    public AppKey Key { get; }

    public string DisplayName { get; private set; } = string.Empty;

    public string? ExecutablePath { get; private set; }

    public string? IconPath { get; private set; }

    public bool IsSystemSounds { get; private set; }

    /// <summary>Loudest session volume. Setting a volume aligns every session to the same value.</summary>
    public float Volume { get; private set; }

    /// <summary>True only when every session is muted.</summary>
    public bool IsMuted { get; private set; }

    /// <summary>True when at least one session is currently rendering audio.</summary>
    public bool IsActive { get; private set; }

    public int SessionCount => _sessions.Count;

    public IReadOnlyCollection<string> SessionIds => _sessions.Keys;

    internal IEnumerable<AudioSessionInfo> Sessions => _sessions.Values;

    internal bool IsEmpty => _sessions.Count == 0;

    internal void Upsert(AudioSessionInfo session)
    {
        _sessions[session.SessionId] = session;
        Recompute();
    }

    internal bool Remove(string sessionId)
    {
        var removed = _sessions.Remove(sessionId);
        if (removed && _sessions.Count > 0)
        {
            Recompute();
        }

        return removed;
    }

    internal bool Contains(string sessionId) => _sessions.ContainsKey(sessionId);

    /// <summary>Optimistic local update after a user command (engine does not echo our own changes).</summary>
    internal void ApplyVolume(float volume)
    {
        foreach (var id in _sessions.Keys.ToArray())
        {
            _sessions[id] = _sessions[id] with { Volume = volume };
        }

        Recompute();
    }

    internal void ApplyMute(bool muted)
    {
        foreach (var id in _sessions.Keys.ToArray())
        {
            _sessions[id] = _sessions[id] with { IsMuted = muted };
        }

        Recompute();
    }

    private void Recompute()
    {
        // Prefer metadata from the session that has the most information.
        var best = _sessions.Values
            .OrderByDescending(s => s.ExecutablePath is not null)
            .ThenByDescending(s => s.Activity == SessionActivity.Active)
            .First();

        DisplayName = best.DisplayName;
        ExecutablePath = best.ExecutablePath;
        IconPath = _sessions.Values.Select(s => s.IconPath).FirstOrDefault(p => !string.IsNullOrEmpty(p));
        IsSystemSounds = best.IsSystemSounds;
        Volume = _sessions.Values.Max(s => s.Volume);
        IsMuted = _sessions.Values.All(s => s.IsMuted);
        IsActive = _sessions.Values.Any(s => s.Activity == SessionActivity.Active);
    }
}
