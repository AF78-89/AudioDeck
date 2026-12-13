namespace AudioDeck.Core.Audio;

/// <summary>
/// Abstraction over the OS audio stack. The Windows implementation lives in
/// AudioDeck.Audio.Windows; tests use an in-memory fake.
///
/// Threading contract: every event is raised on the synchronization context supplied to the
/// implementation (the UI thread in the app). Command methods may be called from that thread
/// and never block on COM. Changes made through this interface are NOT echoed back as
/// <see cref="SessionChanged"/>/<see cref="MasterChanged"/>; only external changes are
/// (another app, the Windows volume mixer, media keys).
/// </summary>
public interface IAudioEngine : IDisposable
{
    AudioEngineStatus Status { get; }

    /// <summary>Status changed (sidebar indicator, error/empty states).</summary>
    event EventHandler<AudioEngineStatus>? StatusChanged;

    /// <summary>The full session list was replaced (startup, default device change, recovery).</summary>
    event EventHandler<IReadOnlyList<AudioSessionInfo>>? SessionsReset;

    event EventHandler<AudioSessionInfo>? SessionAdded;

    /// <summary>Argument is the <see cref="AudioSessionInfo.SessionId"/>.</summary>
    event EventHandler<string>? SessionRemoved;

    /// <summary>Volume, mute, activity or name changed externally.</summary>
    event EventHandler<AudioSessionInfo>? SessionChanged;

    /// <summary>Master volume/mute changed externally, or the default device changed (null = none).</summary>
    event EventHandler<MasterInfo?>? MasterChanged;

    /// <summary>Starts the engine. Results arrive through the events above.</summary>
    void Start();

    /// <summary>Tears everything down and re-enumerates. Used by "Retry" and after resume.</summary>
    void Restart();

    void SetSessionVolume(string sessionId, float volume);

    void SetSessionMute(string sessionId, bool muted);

    void SetMasterVolume(float volume);

    void SetMasterMute(bool muted);

    /// <summary>Latest peak amplitude (0..1) of a session. Lock-free; safe to call every frame.</summary>
    float GetSessionPeak(string sessionId);

    /// <summary>Latest peak amplitude (0..1) of the default output device.</summary>
    float GetMasterPeak();

    /// <summary>When false the engine stops polling peak meters (window hidden → near-zero CPU).</summary>
    bool MetersEnabled { get; set; }

    /// <summary>Peak polling interval in milliseconds (clamped to 16..100).</summary>
    int MeterIntervalMs { get; set; }
}
