using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AudioDeck.App.Infrastructure;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Settings;
#if !STEAM
using Velopack;
using Velopack.Sources;
#endif

namespace AudioDeck.App.Services;

public enum UpdateState
{
    /// <summary>Not available: Steam build, run from source/IDE, or no update repository configured.</summary>
    Unavailable,
    Idle,
    Checking,
    UpToDate,
    Downloading,
    ReadyToRestart,
    Failed,
}

/// <summary>
/// Automatic updates from GitHub Releases (Velopack). Checks 20 s after start and then every 6 h,
/// downloads in the background (delta packages when possible), and lets the user restart when
/// convenient. If they never click, the update is applied silently when the app exits.
/// Errors (offline, GitHub rate limit) are logged and never interrupt the user.
/// Steam builds (DistributionChannel=Steam) compile this out: Steam handles updates there.
/// </summary>
public sealed class UpdateService : ObservableObject
{
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    private readonly AppSettings _settings;
    private readonly Action _requestSave;
    private readonly Action _beforeRestart;
    private readonly DispatcherTimer _timer;
    private UpdateState _state = UpdateState.Unavailable;
    private string? _newVersion;
    private int _progress;

#if !STEAM
    private readonly UpdateManager? _manager;
    private UpdateInfo? _pending;
#endif

    public UpdateService(AppSettings settings, Action requestSave, Action beforeRestart)
    {
        _settings = settings;
        _requestSave = requestSave;
        _beforeRestart = beforeRestart;
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = FirstCheckDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = CheckInterval;
            await CheckAsync(userInitiated: false).ConfigureAwait(true);
        };

        CheckNowCommand = new RelayCommand(
            () => _ = CheckAsync(userInitiated: true),
            () => IsAvailable && State is not (UpdateState.Checking or UpdateState.Downloading or UpdateState.ReadyToRestart));
        RestartCommand = new RelayCommand(RestartToUpdate, () => State == UpdateState.ReadyToRestart);

        RepositoryUrl = Assembly.GetEntryAssembly()?
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UpdateRepoUrl")?.Value;

#if !STEAM
        try
        {
            if (!string.IsNullOrWhiteSpace(RepositoryUrl))
            {
                var manager = new UpdateManager(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
                if (manager.IsInstalled)
                {
                    _manager = manager;
                    _state = UpdateState.Idle;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Updater unavailable: {ex.Message}");
        }
#endif
        Log.Info($"Updates: {(IsAvailable ? $"enabled ({RepositoryUrl})" : "unavailable (not an installed GitHub build)")}");
    }

    /// <summary>GitHub repository releases are read from (set at build time by the release workflow).</summary>
    public string? RepositoryUrl { get; }

    public bool IsAvailable => _state != UpdateState.Unavailable;

    public UpdateState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                OnPropertyChanged(nameof(StatusText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string? NewVersion
    {
        get => _newVersion;
        private set => Set(ref _newVersion, value);
    }

    public int Progress
    {
        get => _progress;
        private set
        {
            if (Set(ref _progress, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public bool AutoCheck
    {
        get => _settings.CheckForUpdates;
        set
        {
            if (_settings.CheckForUpdates == value)
            {
                return;
            }

            _settings.CheckForUpdates = value;
            OnPropertyChanged();
            _requestSave();
            if (value)
            {
                Start();
            }
            else
            {
                _timer.Stop();
            }
        }
    }

    public string StatusText => State switch
    {
        UpdateState.Unavailable => Loc.Get("Update.Unavailable"),
        UpdateState.Checking => Loc.Get("Update.Checking"),
        UpdateState.UpToDate => Loc.Get("Update.UpToDate"),
        UpdateState.Downloading => Loc.Format("Update.DownloadingFormat", NewVersion ?? "?", Progress),
        UpdateState.ReadyToRestart => Loc.Format("Update.ReadyFormat", NewVersion ?? "?"),
        UpdateState.Failed => Loc.Get("Update.Failed"),
        _ => string.Empty,
    };

    public ICommand CheckNowCommand { get; }

    public ICommand RestartCommand { get; }

    public void Start()
    {
        if (IsAvailable && AutoCheck && !_timer.IsEnabled)
        {
            _timer.Interval = FirstCheckDelay;
            _timer.Start();
        }
    }

    /// <summary>Called on exit: applies a downloaded update silently, without restarting.</summary>
    public void ApplyPendingOnExit()
    {
#if !STEAM
        if (_manager is not null && _pending is not null)
        {
            try
            {
                _manager.WaitExitThenApplyUpdates(_pending.TargetFullRelease, silent: true, restart: false);
            }
            catch (Exception ex)
            {
                Log.Warn($"Could not schedule update on exit: {ex.Message}");
            }
        }
#endif
    }

    private async Task CheckAsync(bool userInitiated)
    {
#if !STEAM
        if (_manager is null || State is UpdateState.Checking or UpdateState.Downloading or UpdateState.ReadyToRestart)
        {
            return;
        }

        State = UpdateState.Checking;
        try
        {
            var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(true);
            if (info is null)
            {
                State = UpdateState.UpToDate;
                return;
            }

            NewVersion = info.TargetFullRelease.Version.ToString();
            Progress = 0;
            State = UpdateState.Downloading;
            Log.Info($"Downloading update {NewVersion}.");

            var dispatcher = Application.Current.Dispatcher;
            await _manager.DownloadUpdatesAsync(info, p => dispatcher.InvokeAsync(() => Progress = p)).ConfigureAwait(true);

            _pending = info;
            State = UpdateState.ReadyToRestart;
            Log.Info($"Update {NewVersion} ready.");
        }
        catch (Exception ex)
        {
            // Offline, GitHub rate limit (60 requests/hour/IP), etc. Never bother the user with it
            // unless they explicitly asked.
            Log.Warn($"Update check failed: {ex.Message}");
            State = userInitiated ? UpdateState.Failed : UpdateState.Idle;
        }
#else
        await Task.CompletedTask.ConfigureAwait(true);
#endif
    }

    private void RestartToUpdate()
    {
#if !STEAM
        if (_manager is null || _pending is null)
        {
            return;
        }

        Log.Info($"Restarting to apply update {NewVersion}.");
        _beforeRestart();
        _manager.ApplyUpdatesAndRestart(_pending.TargetFullRelease);
#endif
    }
}
