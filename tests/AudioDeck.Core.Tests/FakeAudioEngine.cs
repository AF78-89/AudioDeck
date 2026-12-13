using AudioDeck.Core.Audio;

namespace AudioDeck.Core.Tests;

/// <summary>In-memory engine: raises events synchronously and records every command.</summary>
internal sealed class FakeAudioEngine : IAudioEngine
{
    public List<(string Id, float Volume)> VolumeCalls { get; } = [];

    public List<(string Id, bool Muted)> MuteCalls { get; } = [];

    public Dictionary<string, float> Peaks { get; } = [];

    public float? MasterVolumeSet { get; private set; }

    public AudioEngineStatus Status { get; private set; } = AudioEngineStatus.Stopped;

    public bool MetersEnabled { get; set; }

    public int MeterIntervalMs { get; set; } = 33;

    public event EventHandler<AudioEngineStatus>? StatusChanged;

    public event EventHandler<IReadOnlyList<AudioSessionInfo>>? SessionsReset;

    public event EventHandler<AudioSessionInfo>? SessionAdded;

    public event EventHandler<string>? SessionRemoved;

    public event EventHandler<AudioSessionInfo>? SessionChanged;

    public event EventHandler<MasterInfo?>? MasterChanged;

    public void Start()
    {
        Status = AudioEngineStatus.Running;
        StatusChanged?.Invoke(this, Status);
    }

    public void Restart() => Start();

    public void RaiseReset(params AudioSessionInfo[] sessions) => SessionsReset?.Invoke(this, sessions);

    public void RaiseAdded(AudioSessionInfo s) => SessionAdded?.Invoke(this, s);

    public void RaiseChanged(AudioSessionInfo s) => SessionChanged?.Invoke(this, s);

    public void RaiseRemoved(string id) => SessionRemoved?.Invoke(this, id);

    public void RaiseMaster(MasterInfo? m) => MasterChanged?.Invoke(this, m);

    public void SetSessionVolume(string sessionId, float volume) => VolumeCalls.Add((sessionId, volume));

    public void SetSessionMute(string sessionId, bool muted) => MuteCalls.Add((sessionId, muted));

    public void SetMasterVolume(float volume) => MasterVolumeSet = volume;

    public void SetMasterMute(bool muted)
    {
    }

    public float GetSessionPeak(string sessionId) => Peaks.GetValueOrDefault(sessionId);

    public float GetMasterPeak() => 0;

    public void Dispose()
    {
    }

    public static AudioSessionInfo Session(
        string id,
        string exe,
        float volume = 1f,
        bool muted = false,
        SessionActivity activity = SessionActivity.Active,
        int pid = 100) =>
        new(id, AppIdentity.FromExecutablePath(exe), pid, exe, $@"C:\Apps\{exe}", null, volume, muted, activity, false);
}
