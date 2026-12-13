using System.Windows.Input;
using System.Windows.Media;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Audio;

namespace AudioDeck.App.ViewModels;

/// <summary>
/// Shared state of a channel strip (master or application).
/// User edits flow out through <see cref="OnUserVolume"/>/<see cref="OnUserMute"/>; model updates
/// come in through <see cref="ApplyModel"/> without re-triggering commands.
/// </summary>
public abstract class ChannelViewModelBase : ObservableObject
{
    private static readonly Brush[] TilePalette =
    [
        Frozen("#2A2F5C"), Frozen("#2B4A4F"), Frozen("#4A2F4F"), Frozen("#4F3F2A"), Frozen("#2F4A33"), Frozen("#3A3350"),
    ];

    private readonly MeterSmoother _meter = new();
    private string _name = string.Empty;
    private string _statusText = string.Empty;
    private ImageSource? _icon;
    private double _volume;
    private bool _isMuted;
    private bool _isActive;
    private double _meterLevel;
    private double _meterPeak;
    private string? _detailTooltip;
    private bool _isDragging;

    protected ChannelViewModelBase()
    {
        ToggleMuteCommand = new RelayCommand(() => IsMuted = !IsMuted);
    }

    public abstract bool IsMaster { get; }

    /// <summary>False for a pinned channel whose app is not running (strip shown, controls disabled).</summary>
    public virtual bool IsOnline => true;

    /// <summary>True while this strip is being dragged to a new position.</summary>
    public bool IsDragging
    {
        get => _isDragging;
        set => Set(ref _isDragging, value);
    }

    public ICommand ToggleMuteCommand { get; }

    public string Name
    {
        get => _name;
        protected set
        {
            if (Set(ref _name, value))
            {
                OnPropertyChanged(nameof(Initials));
                OnPropertyChanged(nameof(AutomationName));
                OnPropertyChanged(nameof(MuteTooltip));
            }
        }
    }

    public string Initials => string.IsNullOrWhiteSpace(Name) ? "?" : char.ToUpperInvariant(Name.Trim()[0]).ToString();

    public Brush TileBrush => TilePalette[StableHash(TileSeed) % TilePalette.Length];

    protected virtual string TileSeed => Name;

    public string StatusText
    {
        get => _statusText;
        protected set => Set(ref _statusText, value);
    }

    public string? DetailTooltip
    {
        get => _detailTooltip;
        protected set => Set(ref _detailTooltip, value);
    }

    public ImageSource? Icon
    {
        get => _icon;
        protected set => Set(ref _icon, value);
    }

    /// <summary>Slider value, 0..100. Setting it from the UI changes the real Windows volume.</summary>
    public double Volume
    {
        get => _volume;
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (Set(ref _volume, value))
            {
                OnPropertyChanged(nameof(VolumePercent));
                OnUserVolume(VolumeMath.FromPercent(value));
            }
        }
    }

    public int VolumePercent => (int)Math.Round(_volume, MidpointRounding.AwayFromZero);

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (Set(ref _isMuted, value))
            {
                OnPropertyChanged(nameof(MuteTooltip));
                RefreshStatus();
                OnUserMute(value);
            }
        }
    }

    public bool IsActive
    {
        get => _isActive;
        protected set
        {
            if (Set(ref _isActive, value))
            {
                RefreshStatus();
            }
        }
    }

    public double MeterLevel
    {
        get => _meterLevel;
        private set => Set(ref _meterLevel, value);
    }

    public double MeterPeak
    {
        get => _meterPeak;
        private set => Set(ref _meterPeak, value);
    }

    public string MuteTooltip => Loc.Get(IsMuted ? "Channel.Unmute" : "Channel.Mute") + " · " + Name;

    public string AutomationName => Loc.Format("Channel.VolumeName", Name);

    /// <summary>Called once per meter frame with the raw linear peak (0..1).</summary>
    public void UpdateMeter(float rawPeak, double elapsedSeconds)
    {
        var target = IsMuted ? 0 : VolumeMath.AmplitudeToMeter(rawPeak);
        if (_meter.Update(target, elapsedSeconds))
        {
            MeterLevel = _meter.Level;
            MeterPeak = _meter.Peak;
        }
    }

    protected void ResetMeter()
    {
        _meter.Reset();
        MeterLevel = 0;
        MeterPeak = 0;
    }

    /// <summary>Re-reads localized strings after a language change.</summary>
    public virtual void RefreshLocalization()
    {
        OnPropertyChanged(nameof(MuteTooltip));
        OnPropertyChanged(nameof(AutomationName));
        RefreshStatus();
    }

    protected void ApplyModel(float volume, bool muted)
    {
        var percent = volume * 100.0;
        if (Math.Abs(percent - _volume) > 0.01)
        {
            _volume = percent;
            OnPropertyChanged(nameof(Volume));
            OnPropertyChanged(nameof(VolumePercent));
        }

        if (muted != _isMuted)
        {
            _isMuted = muted;
            OnPropertyChanged(nameof(IsMuted));
            OnPropertyChanged(nameof(MuteTooltip));
            RefreshStatus();
        }
    }

    protected virtual void RefreshStatus() =>
        StatusText = Loc.Get(IsMuted ? "Channel.Muted" : IsActive ? "Channel.Playing" : "Channel.Idle");

    protected abstract void OnUserVolume(float volume);

    protected abstract void OnUserMute(bool muted);

    /// <summary>FNV-1a: the same app always gets the same tile colour across launches.</summary>
    private static int StableHash(string s)
    {
        var hash = 2166136261u;
        foreach (var c in s)
        {
            hash = (hash ^ c) * 16777619u;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    private static SolidColorBrush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
