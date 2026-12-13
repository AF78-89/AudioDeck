namespace AudioDeck.Core.Audio;

/// <summary>Mirrors Windows AudioSessionState.</summary>
public enum SessionActivity
{
    Inactive = 0,
    Active = 1,
    Expired = 2,
}

/// <summary>Overall health of the audio engine, shown in the sidebar status indicator.</summary>
public enum AudioEngineStatus
{
    Starting,
    Running,
    /// <summary>No active output device (e.g. headset unplugged and nothing else available).</summary>
    NoOutputDevice,
    /// <summary>The engine failed and is waiting for a retry.</summary>
    Faulted,
    Stopped,
}

/// <summary>
/// Immutable snapshot of one Windows audio session. The engine emits a new instance whenever
/// something changes. <see cref="SessionId"/> is the session *instance* identifier: unique per
/// session while it lives, never persisted (persistence uses <see cref="App"/>).
/// </summary>
public sealed record AudioSessionInfo(
    string SessionId,
    AppKey App,
    int ProcessId,
    string DisplayName,
    string? ExecutablePath,
    string? IconPath,
    float Volume,
    bool IsMuted,
    SessionActivity Activity,
    bool IsSystemSounds);

/// <summary>Snapshot of the default output endpoint (the "master" channel).</summary>
public sealed record MasterInfo(
    string DeviceId,
    string DeviceName,
    float Volume,
    bool IsMuted);
