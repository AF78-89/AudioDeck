using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Diagnostics;
using AudioDeck.Core.Mixer;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.ViewModels;

/// <summary>Organisation actions a channel can ask the mixer to perform (channel options menu).</summary>
public interface IChannelOrganizer
{
    void TogglePin(AppChannelViewModel channel);

    void Hide(AppChannelViewModel channel);

    void Step(AppChannelViewModel channel, int direction);

    void ToggleGame(AppChannelViewModel channel);
}

/// <summary>
/// Channel strip for one application (all of its audio sessions). Can also represent a
/// pinned application that is not running ("offline"): it keeps its place, name and icon,
/// and comes back to life as soon as the app opens an audio session.
/// </summary>
public sealed class AppChannelViewModel : ChannelViewModelBase
{
    private readonly ChannelRegistry _registry;
    private string? _iconSourceKey;
    private bool _isPinned;
    private bool _isGame;
    private string? _shortcutText;

    public AppChannelViewModel(AppKey key, ChannelRegistry registry, IChannelOrganizer organizer)
    {
        _registry = registry;
        Key = key;
        TogglePinCommand = new RelayCommand(() => organizer.TogglePin(this));
        HideCommand = new RelayCommand(() => organizer.Hide(this), () => !IsPinned);
        MoveEarlierCommand = new RelayCommand(() => organizer.Step(this, -1));
        MoveLaterCommand = new RelayCommand(() => organizer.Step(this, +1));
        ResetVolumeCommand = new RelayCommand(() => Volume = 100, () => IsOnline);
        ToggleGameCommand = new RelayCommand(() => organizer.ToggleGame(this), () => !Key.IsSpecial);
    }

    public AppKey Key { get; }

    /// <summary>Live channel, or null while a pinned app is not running.</summary>
    public AppChannel? Model { get; private set; }

    public override bool IsOnline => Model is not null;

    public bool IsSystemSounds => Model?.IsSystemSounds ?? Key == AppKey.SystemSounds;

    public override bool IsMaster => false;

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (Set(ref _isPinned, value))
            {
                OnPropertyChanged(nameof(PinLabel));
            }
        }
    }

    public string PinLabel => Loc.Get(IsPinned ? "Channel.Unpin" : "Channel.Pin");

    public ICommand TogglePinCommand { get; }

    public ICommand HideCommand { get; }

    public ICommand MoveEarlierCommand { get; }

    public ICommand MoveLaterCommand { get; }

    public ICommand ResetVolumeCommand { get; }

    public ICommand ToggleGameCommand { get; }

    /// <summary>Detected (or user-marked) game: target of "@game" in macros and profiles.</summary>
    public bool IsGame
    {
        get => _isGame;
        set
        {
            if (Set(ref _isGame, value))
            {
                OnPropertyChanged(nameof(GameMenuLabel));
            }
        }
    }

    public string GameMenuLabel => Loc.Get(IsGame ? "Channel.NotGame" : "Channel.MarkGame");

    /// <summary>Shortcuts of enabled macros acting on this app (e.g. "Ctrl + Alt + 1").</summary>
    public string? ShortcutText
    {
        get => _shortcutText;
        set => Set(ref _shortcutText, value);
    }

    protected override string TileSeed => Key.Value;

    /// <summary>Binds the view model to a live channel (app opened audio, or a refresh).</summary>
    public void Update(AppChannel channel)
    {
        var wasOnline = IsOnline;
        Model = channel;
        Name = channel.IsSystemSounds ? Loc.Get("Channel.SystemSounds") : channel.DisplayName;
        IsActive = channel.IsActive;
        ApplyModel(channel.Volume, channel.IsMuted);
        DetailTooltip = channel.SessionCount > 1 ? Loc.Format("Channel.SessionsFormat", channel.SessionCount) : null;
        if (!wasOnline)
        {
            OnPropertyChanged(nameof(IsOnline));
            RefreshStatus();
        }

        LoadIconIfChanged(channel.ExecutablePath, channel.IconPath);
    }

    /// <summary>The app closed but the channel is pinned: keep it as an offline placeholder.</summary>
    public void GoOffline(PinnedApp pin)
    {
        Model = null;
        Name = string.IsNullOrWhiteSpace(pin.DisplayName) ? Key.Value : pin.DisplayName;
        IsActive = false;
        DetailTooltip = null;
        ResetMeter();
        OnPropertyChanged(nameof(IsOnline));
        RefreshStatus();
        LoadIconIfChanged(pin.ExecutablePath, null);
    }

    public override void RefreshLocalization()
    {
        if (IsSystemSounds)
        {
            Name = Loc.Get("Channel.SystemSounds");
        }

        DetailTooltip = Model is { SessionCount: > 1 } m ? Loc.Format("Channel.SessionsFormat", m.SessionCount) : null;
        OnPropertyChanged(nameof(PinLabel));
        OnPropertyChanged(nameof(GameMenuLabel));
        base.RefreshLocalization();
    }

    protected override void RefreshStatus()
    {
        if (!IsOnline)
        {
            StatusText = Loc.Get("Channel.Offline");
            return;
        }

        base.RefreshStatus();
    }

    protected override void OnUserVolume(float volume)
    {
        if (IsOnline)
        {
            _registry.SetVolume(Key, volume);
        }
    }

    protected override void OnUserMute(bool muted)
    {
        if (IsOnline)
        {
            _registry.SetMute(Key, muted);
        }
    }

    private async void LoadIconIfChanged(string? executablePath, string? iconPath)
    {
        var sourceKey = $"{executablePath}|{iconPath}";
        if (sourceKey == _iconSourceKey || (executablePath is null && iconPath is null && Icon is not null))
        {
            return;
        }

        _iconSourceKey = sourceKey;
        try
        {
            // Session-provided icon paths (e.g. system sounds) win; otherwise the executable icon.
            var icon = await IconService.GetAsync(executablePath, iconPath).ConfigureAwait(true)
                       ?? (iconPath is not null
                           ? await IconService.GetAsync(executablePath, null).ConfigureAwait(true)
                           : null);
            if (sourceKey == _iconSourceKey && icon is not null)
            {
                Icon = icon;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"Icon load failed for {Key}: {ex.Message}");
        }
    }
}
