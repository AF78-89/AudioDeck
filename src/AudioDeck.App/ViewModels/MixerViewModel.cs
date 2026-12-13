using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.ViewModels;

public enum MixerState
{
    Loading,
    Ready,
    Empty,
    NoDevice,
    Error,
}

/// <summary>
/// Audio Mixer: master strip + one strip per application, ordered by <see cref="ChannelOrdering"/>
/// (pins, saved drag-and-drop order, hidden channels). Also feeds the Mini Mixer (<see cref="Favorites"/>).
/// </summary>
public sealed class MixerViewModel : ObservableObject, IDisposable, IChannelOrganizer
{
    private readonly IAudioEngine _engine;
    private readonly ChannelRegistry _registry;
    private readonly MixerLayoutSettings _layout;
    private readonly Action _requestSave;
    private readonly Dictionary<AppKey, AppChannelViewModel> _all = new();
    private readonly HashSet<object> _meterDemand = [];
    private readonly DispatcherTimer _meterTimer;
    private readonly Stopwatch _frameClock = new();
    private MixerState _state = MixerState.Loading;
    private bool _hasMaster;
    private bool _isCompact;
    private int _hiddenCount;

    public MixerViewModel(IAudioEngine engine, ChannelRegistry registry, AppSettings settings, Action requestSave)
    {
        _engine = engine;
        _registry = registry;
        _layout = settings.Mixer;
        _requestSave = requestSave;
        Master = new MasterChannelViewModel(registry);
        RetryCommand = new RelayCommand(() => _engine.Restart());
        ShowHiddenCommand = new RelayCommand(ShowHidden, () => HiddenCount > 0);

        _registry.ChannelsReset += (_, _) => OnChannelsReset();
        _registry.ChannelAdded += (_, c) => Attach(c);
        _registry.ChannelRemoved += (_, c) => Detach(c.Key);
        _registry.ChannelChanged += (_, c) => OnChannelChanged(c);
        _registry.MasterChanged += (_, m) => OnMasterChanged(m);
        _engine.StatusChanged += (_, _) => RefreshState();

        _meterTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(settings.MeterRefreshHz, 10, 60)),
        };
        _meterTimer.Tick += OnMeterFrame;
        _engine.MeterIntervalMs = (int)_meterTimer.Interval.TotalMilliseconds;

        Loc.LanguageChanged += (_, _) => RefreshLocalization();

        // Pinned apps are visible from the first frame, even before the engine reports in.
        Arrange();
    }

    /// <summary>Shortcut labels per app (set by the app once macros exist).</summary>
    public Func<AppKey, string?>? ShortcutsFor { get; set; }

    /// <summary>Game detection (set by the app).</summary>
    public Func<AppKey, bool>? IsGameFunc { get; set; }

    /// <summary>"Mark as game / Not a game" (set by the app).</summary>
    public Action<AppKey>? ToggleGameAction { get; set; }

    public void SetMeterRate(int hz)
    {
        _meterTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(hz, 10, 60));
        _engine.MeterIntervalMs = (int)_meterTimer.Interval.TotalMilliseconds;
    }

    /// <summary>Refreshes game badges and shortcut labels on every channel.</summary>
    public void RefreshAnnotations()
    {
        foreach (var c in _all.Values)
        {
            c.IsGame = c.IsOnline && (IsGameFunc?.Invoke(c.Key) ?? false);
            c.ShortcutText = ShortcutsFor?.Invoke(c.Key);
        }
    }

    public void ToggleGame(AppChannelViewModel channel)
    {
        ToggleGameAction?.Invoke(channel.Key);
        RefreshAnnotations();
    }

    /// <summary>Displayed channels, in order (pinned first, offline pinned included, hidden excluded).</summary>
    public ObservableCollection<AppChannelViewModel> Channels { get; } = [];

    /// <summary>Pinned channels, same order as in the mixer. Shown in the Mini Mixer.</summary>
    public ObservableCollection<AppChannelViewModel> Favorites { get; } = [];

    public MasterChannelViewModel Master { get; }

    public ICommand RetryCommand { get; }

    public ICommand ShowHiddenCommand { get; }

    public MixerState State
    {
        get => _state;
        private set => Set(ref _state, value);
    }

    public bool HasMaster
    {
        get => _hasMaster;
        private set => Set(ref _hasMaster, value);
    }

    /// <summary>Compact rows with horizontal sliders instead of vertical fader strips (set by the window).</summary>
    public bool IsCompact
    {
        get => _isCompact;
        set => Set(ref _isCompact, value);
    }

    public int HiddenCount
    {
        get => _hiddenCount;
        private set
        {
            if (Set(ref _hiddenCount, value))
            {
                OnPropertyChanged(nameof(HiddenText));
                OnPropertyChanged(nameof(HasHidden));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasHidden => HiddenCount > 0;

    public string HiddenText => Loc.Format("Mixer.HiddenFormat", HiddenCount);

    public string OutputText => HasMaster ? Loc.Format("Mixer.OutputFormat", Master.DeviceName) : string.Empty;

    public string AppCountText
    {
        get
        {
            var online = Channels.Count(c => c.IsOnline);
            return online == 1 ? Loc.Get("Mixer.AppCountOne") : Loc.Format("Mixer.AppCountMany", online);
        }
    }

    // =========================================================================== Meters

    /// <summary>
    /// Each visible surface (main window, Mini Mixer) registers its demand; meters run while at least
    /// one is visible, and stop entirely otherwise (near-zero CPU when everything is hidden).
    /// </summary>
    public void SetMeterDemand(object source, bool visible)
    {
        if (visible)
        {
            _meterDemand.Add(source);
        }
        else
        {
            _meterDemand.Remove(source);
        }

        var running = _meterDemand.Count > 0;
        _engine.MetersEnabled = running;
        if (running && !_meterTimer.IsEnabled)
        {
            _frameClock.Restart();
            _meterTimer.Start();
        }
        else if (!running)
        {
            _meterTimer.Stop();
        }
    }

    private void OnMeterFrame(object? sender, EventArgs e)
    {
        var dt = _frameClock.Elapsed.TotalSeconds;
        _frameClock.Restart();

        if (HasMaster)
        {
            Master.UpdateMeter(_engine.GetMasterPeak(), dt);
        }

        foreach (var channel in Channels)
        {
            if (channel.Model is { } model)
            {
                channel.UpdateMeter(_registry.GetPeak(model), dt);
            }
        }
    }

    // =========================================================================== Organisation

    public void TogglePin(AppChannelViewModel channel)
    {
        var key = channel.Key.Value;
        if (_layout.IsPinned(key))
        {
            _layout.Pinned.RemoveAll(p => p.Key == key);
            channel.IsPinned = false;
            if (!channel.IsOnline)
            {
                _all.Remove(channel.Key);
            }
        }
        else
        {
            _layout.Pinned.Add(new PinnedApp
            {
                Key = key,
                DisplayName = channel.Name,
                ExecutablePath = channel.Model?.ExecutablePath,
            });
            _layout.Hidden.Remove(key);
            channel.IsPinned = true;
        }

        Arrange();
        _requestSave();
    }

    public void Hide(AppChannelViewModel channel)
    {
        if (channel.IsPinned || _layout.IsHidden(channel.Key.Value))
        {
            return;
        }

        _layout.Hidden.Add(channel.Key.Value);
        Arrange();
        _requestSave();
    }

    public void Step(AppChannelViewModel channel, int direction)
    {
        if (ChannelOrdering.Step(_layout, DisplayedKeys(), channel.Key.Value, direction))
        {
            Arrange();
            _requestSave();
        }
    }

    /// <summary>Live drag and drop: called repeatedly while dragging over other channels.</summary>
    public void MoveChannel(string sourceKey, string targetKey)
    {
        if (ChannelOrdering.Move(_layout, DisplayedKeys(), sourceKey, targetKey))
        {
            Arrange();
            _requestSave();
        }
    }

    private void ShowHidden()
    {
        _layout.Hidden.Clear();
        Arrange();
        _requestSave();
    }

    // =========================================================================== Registry events

    private void OnChannelsReset()
    {
        foreach (var vm in _all.Values.ToList())
        {
            if (vm.IsPinned)
            {
                vm.GoOffline(PinFor(vm.Key));
            }
            else
            {
                _all.Remove(vm.Key);
            }
        }

        foreach (var c in _registry.Channels)
        {
            GetOrCreate(c.Key).Update(c);
        }

        Arrange();
    }

    private void Attach(AppChannel channel)
    {
        GetOrCreate(channel.Key).Update(channel);
        RememberPinnedDetails(channel);
        Arrange();
    }

    private void Detach(AppKey key)
    {
        if (!_all.TryGetValue(key, out var vm))
        {
            return;
        }

        if (vm.IsPinned)
        {
            vm.GoOffline(PinFor(key));
        }
        else
        {
            _all.Remove(key);
        }

        Arrange();
    }

    private void OnChannelChanged(AppChannel channel)
    {
        if (_all.TryGetValue(channel.Key, out var vm))
        {
            vm.Update(channel);
            RememberPinnedDetails(channel);
        }
    }

    /// <summary>Keeps the offline name/icon of pinned apps fresh.</summary>
    private void RememberPinnedDetails(AppChannel channel)
    {
        var pin = _layout.Pinned.FirstOrDefault(p => p.Key == channel.Key.Value);
        if (pin is not null && !channel.IsSystemSounds)
        {
            pin.DisplayName = channel.DisplayName;
            pin.ExecutablePath = channel.ExecutablePath ?? pin.ExecutablePath;
        }
    }

    private void OnMasterChanged(MasterInfo? master)
    {
        if (master is not null)
        {
            Master.Update(master);
        }

        HasMaster = master is not null;
        OnPropertyChanged(nameof(OutputText));
        RefreshState();
    }

    // =========================================================================== Ordering

    /// <summary>Recomputes order and syncs both collections with minimal moves (no flicker, drag keeps working).</summary>
    private void Arrange()
    {
        var liveKeys = _registry.Channels.Select(c => c.Key.Value).ToList();
        var ordered = ChannelOrdering.Arrange(liveKeys, _layout, AppKey.SystemSounds.Value);

        var target = new List<AppChannelViewModel>(ordered.Count);
        foreach (var key in ordered)
        {
            var appKey = new AppKey(key);
            if (!_all.TryGetValue(appKey, out var vm))
            {
                // Pinned app that is not running.
                vm = GetOrCreate(appKey);
                vm.GoOffline(PinFor(appKey));
            }

            vm.IsPinned = _layout.IsPinned(key);
            target.Add(vm);
        }

        Sync(Channels, target);
        Sync(Favorites, target.Where(c => c.IsPinned).ToList());
        HiddenCount = liveKeys.Count(_layout.IsHidden);
        OnPropertyChanged(nameof(AppCountText));
        RefreshAnnotations();
        RefreshState();
    }

    private static void Sync(ObservableCollection<AppChannelViewModel> collection, IReadOnlyList<AppChannelViewModel> target)
    {
        for (var i = 0; i < target.Count; i++)
        {
            if (i < collection.Count && ReferenceEquals(collection[i], target[i]))
            {
                continue;
            }

            var existing = collection.IndexOf(target[i]);
            if (existing >= 0)
            {
                collection.Move(existing, i);
            }
            else
            {
                collection.Insert(i, target[i]);
            }
        }

        while (collection.Count > target.Count)
        {
            collection.RemoveAt(collection.Count - 1);
        }
    }

    private List<string> DisplayedKeys() => Channels.Select(c => c.Key.Value).ToList();

    private AppChannelViewModel GetOrCreate(AppKey key)
    {
        if (!_all.TryGetValue(key, out var vm))
        {
            vm = new AppChannelViewModel(key, _registry, this) { IsPinned = _layout.IsPinned(key.Value) };
            _all[key] = vm;
        }

        return vm;
    }

    private PinnedApp PinFor(AppKey key) =>
        _layout.Pinned.FirstOrDefault(p => p.Key == key.Value) ?? new PinnedApp { Key = key.Value, DisplayName = key.Value };

    private void RefreshState() =>
        State = _engine.Status switch
        {
            AudioEngineStatus.Starting or AudioEngineStatus.Stopped => MixerState.Loading,
            AudioEngineStatus.NoOutputDevice => MixerState.NoDevice,
            AudioEngineStatus.Faulted => MixerState.Error,
            _ => Channels.Count == 0 ? MixerState.Empty : MixerState.Ready,
        };

    private void RefreshLocalization()
    {
        Master.RefreshLocalization();
        foreach (var c in _all.Values)
        {
            c.RefreshLocalization();
        }

        OnPropertyChanged(nameof(OutputText));
        OnPropertyChanged(nameof(AppCountText));
        OnPropertyChanged(nameof(HiddenText));
    }

    public void Dispose() => _meterTimer.Stop();
}
