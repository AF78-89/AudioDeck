using System.Reflection;
using System.Windows.Input;
using AudioDeck.App.Infrastructure;
using AudioDeck.App.Services;
using AudioDeck.Core.Audio;
using AudioDeck.Core.Settings;

namespace AudioDeck.App.ViewModels;

public enum AppPage
{
    Mixer,
    Macros,
    Profiles,
    Devices,
    Settings,
}

/// <summary>
/// Shell state: engine status, and the second-monitor view options (layout, scale, sidebar,
/// always on top, borderless, fullscreen, Mini Mixer). Window-level effects are applied by
/// MainWindow / App, which observe these properties.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private const double ScaleStep = 0.1;

    private readonly IAudioEngine _engine;
    private readonly AppSettings _settings;
    private readonly Action _requestSave;
    private AppPage _currentPage = AppPage.Mixer;
    private double _viewportWidth = 1280;
    private double _viewportHeight = 760;

    public MainViewModel(IAudioEngine engine, MixerViewModel mixer, UpdateService updates, AppSettings settings, Action requestSave)
    {
        Updates = updates;
        _engine = engine;
        _settings = settings;
        _requestSave = requestSave;
        Mixer = mixer;
        _engine.StatusChanged += (_, _) => OnStatusChanged();
        Loc.LanguageChanged += (_, _) => OnPropertyChanged(nameof(StatusText));

        var informational = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        var plus = informational.IndexOf('+', StringComparison.Ordinal);
        VersionText = "v" + (plus > 0 ? informational[..plus] : informational);

        ToggleSidebarCommand = new RelayCommand(() => IsSidebarVisible = !IsSidebarVisible);
        ToggleAlwaysOnTopCommand = new RelayCommand(() => IsAlwaysOnTop = !IsAlwaysOnTop);
        ToggleBorderlessCommand = new RelayCommand(() => IsBorderless = !IsBorderless);
        ToggleFullscreenCommand = new RelayCommand(() => IsFullscreen = !IsFullscreen);
        ToggleMiniMixerCommand = new RelayCommand(() => IsMiniMixerOpen = !IsMiniMixerOpen);
        ExitImmersiveCommand = new RelayCommand(
            () =>
            {
                IsFullscreen = false;
                IsBorderless = false;
            },
            () => IsFullscreen || IsBorderless);
        ZoomInCommand = new RelayCommand(() => UiScale += ScaleStep, () => UiScale < AppSettings.MaxUiScale);
        ZoomOutCommand = new RelayCommand(() => UiScale -= ScaleStep, () => UiScale > AppSettings.MinUiScale);
        ZoomResetCommand = new RelayCommand(() => UiScale = 1.0);
        CycleLayoutCommand = new RelayCommand(() => LayoutMode = (ChannelLayoutMode)(((int)LayoutMode + 1) % 3));

        UpdateCompact();
    }

    public MixerViewModel Mixer { get; }

    public UpdateService Updates { get; }

    public MacrosViewModel? Macros { get; private set; }

    public ProfilesViewModel? Profiles { get; private set; }

    public DevicesViewModel? Devices { get; private set; }

    public SettingsViewModel? Settings { get; private set; }

    public ProfileService? ProfileService { get; private set; }

    /// <summary>Pages are attached after construction (Settings needs a reference back to this view model).</summary>
    public void AttachPages(MacrosViewModel macros, ProfilesViewModel profiles, DevicesViewModel devices, SettingsViewModel settings, ProfileService profileService)
    {
        Macros = macros;
        Profiles = profiles;
        Devices = devices;
        Settings = settings;
        ProfileService = profileService;
        OnPropertyChanged(string.Empty);
    }

    public AppPage CurrentPage
    {
        get => _currentPage;
        set
        {
            if (!Set(ref _currentPage, value))
            {
                return;
            }

            // Refresh pickers when a page opens (apps, devices and profiles change while it is hidden).
            if (value == AppPage.Macros)
            {
                Macros?.RefreshOptions();
            }
            else if (value == AppPage.Profiles)
            {
                Profiles?.RefreshOptions();
            }

            Devices?.SetVisible(value == AppPage.Devices);
        }
    }

    public ICommand NavigateCommand => _navigate ??= new RelayCommand<AppPage>(p => CurrentPage = p);

    private ICommand? _navigate;

    public string VersionText { get; }

    public AudioEngineStatus EngineStatus => _engine.Status;

    public string StatusText => Loc.Get(_engine.Status switch
    {
        AudioEngineStatus.Starting => "Status.Starting",
        AudioEngineStatus.Running => "Status.Running",
        AudioEngineStatus.NoOutputDevice => "Status.NoDevice",
        AudioEngineStatus.Faulted => "Status.Faulted",
        _ => "Status.Stopped",
    });

    // =========================================================================== View options

    public bool IsSidebarVisible
    {
        get => _settings.Window.SidebarVisible;
        set => Update(value, _settings.Window.SidebarVisible, v => _settings.Window.SidebarVisible = v);
    }

    public bool IsAlwaysOnTop
    {
        get => _settings.Window.AlwaysOnTop;
        set => Update(value, _settings.Window.AlwaysOnTop, v => _settings.Window.AlwaysOnTop = v);
    }

    /// <summary>Hides the title bar; the top edge of the window stays draggable.</summary>
    public bool IsBorderless
    {
        get => _settings.Window.Borderless;
        set
        {
            if (Update(value, _settings.Window.Borderless, v => _settings.Window.Borderless = v))
            {
                OnPropertyChanged(nameof(IsTitleBarVisible));
                OnPropertyChanged(nameof(IsImmersive));
            }
        }
    }

    public bool IsFullscreen
    {
        get => _settings.Window.Fullscreen;
        set
        {
            if (Update(value, _settings.Window.Fullscreen, v => _settings.Window.Fullscreen = v))
            {
                OnPropertyChanged(nameof(IsTitleBarVisible));
                OnPropertyChanged(nameof(IsImmersive));
            }
        }
    }

    public bool IsTitleBarVisible => !IsBorderless && !IsFullscreen;

    /// <summary>True when the title bar is hidden; a hover-revealed control cluster replaces it.</summary>
    public bool IsImmersive => !IsTitleBarVisible;

    public bool IsMiniMixerOpen
    {
        get => _settings.MiniMixer.IsOpen;
        set => Update(value, _settings.MiniMixer.IsOpen, v => _settings.MiniMixer.IsOpen = v);
    }

    public double UiScale
    {
        get => _settings.UiScale;
        set
        {
            var normalized = AppSettings.NormalizeScale(value);
            if (Update(normalized, _settings.UiScale, v => _settings.UiScale = v))
            {
                CommandManager.InvalidateRequerySuggested();
                UpdateCompact();
            }
        }
    }

    public ChannelLayoutMode LayoutMode
    {
        get => _settings.Mixer.Mode;
        set
        {
            if (Update(value, _settings.Mixer.Mode, v => _settings.Mixer.Mode = v))
            {
                UpdateCompact();
            }
        }
    }

    public ICommand ToggleSidebarCommand { get; }

    public ICommand ToggleAlwaysOnTopCommand { get; }

    public ICommand ToggleBorderlessCommand { get; }

    public ICommand ToggleFullscreenCommand { get; }

    public ICommand ToggleMiniMixerCommand { get; }

    public ICommand ExitImmersiveCommand { get; }

    public ICommand ZoomInCommand { get; }

    public ICommand ZoomOutCommand { get; }

    public ICommand ZoomResetCommand { get; }

    public ICommand CycleLayoutCommand { get; }

    /// <summary>Called by the window on resize (in DIPs, before UI scale) to drive the Auto layout.</summary>
    public void ReportViewport(double width, double height)
    {
        _viewportWidth = width;
        _viewportHeight = height;
        UpdateCompact();
    }

    /// <summary>
    /// Auto layout: faders on landscape windows; compact rows on portrait monitors or when the
    /// window is too short for usable faders (effective height accounts for the UI scale).
    /// </summary>
    private void UpdateCompact()
    {
        var effectiveHeight = _viewportHeight / UiScale;
        var effectiveWidth = _viewportWidth / UiScale;
        Mixer.IsCompact = LayoutMode switch
        {
            ChannelLayoutMode.Compact => true,
            ChannelLayoutMode.Faders => false,
            _ => effectiveHeight > effectiveWidth * 1.15 || effectiveHeight < 520,
        };
    }

    private bool Update<T>(T value, T current, Action<T> assign, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(value, current))
        {
            return false;
        }

        assign(value);
        OnPropertyChanged(name);
        _requestSave();
        return true;
    }

    private void OnStatusChanged()
    {
        OnPropertyChanged(nameof(EngineStatus));
        OnPropertyChanged(nameof(StatusText));
    }
}
