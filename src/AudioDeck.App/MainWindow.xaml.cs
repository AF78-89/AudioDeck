using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Shell;
using AudioDeck.App.Services;
using AudioDeck.App.ViewModels;
using AudioDeck.Core.Settings;

namespace AudioDeck.App;

/// <summary>
/// Main window. Applies the window-level effects of the view options in <see cref="MainViewModel"/>
/// (always on top, fullscreen, borderless) and remembers monitor/position/size natively.
/// </summary>
public partial class MainWindow : Window
{
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 760;
    private const double CaptionHeight = 44;

    private readonly MainViewModel _viewModel;
    private readonly AppSettings _settings;
    private bool _isFullscreenApplied;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;

    public MainWindow(MainViewModel viewModel, AppSettings settings)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settings = settings;
        DataContext = viewModel;

        ApplyFirstRunSize();
        Topmost = viewModel.IsAlwaysOnTop;
        ViewPopup.CustomPopupPlacementCallback = PlaceFlyout;

        SourceInitialized += (_, _) =>
        {
            WindowEffects.Apply(this);
            NativeWindowPlacement.Restore(this, _settings.Window.Placement);
        };
        Loaded += (_, _) =>
        {
            ApplyFullscreen(_viewModel.IsFullscreen);
            OnWindowStateChanged();
            UpdateMeters();
        };
        StateChanged += (_, _) => OnWindowStateChanged();
        IsVisibleChanged += (_, _) => UpdateMeters();
        SizeChanged += (_, _) => _viewModel.ReportViewport(ActualWidth, ActualHeight);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>Raised when the window really closes (the app then exits).</summary>
    public event EventHandler? ClosingForShutdown;

    /// <summary>Raised when the window was hidden to the tray instead of closing.</summary>
    public event EventHandler? HiddenToTray;

    /// <summary>When it returns true, the close button hides the window (AudioDeck keeps running in the tray).</summary>
    public Func<bool>? ShouldHideInsteadOfClose { get; set; }

    /// <summary>When it returns true, minimizing hides the window to the tray.</summary>
    public Func<bool>? MinimizeToTray { get; set; }

    public void SaveState() => SavePlacement();

    protected override void OnClosing(CancelEventArgs e)
    {
        SavePlacement();
        if (ShouldHideInsteadOfClose?.Invoke() == true)
        {
            e.Cancel = true;
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
            return;
        }

        base.OnClosing(e);
        if (!e.Cancel)
        {
            ClosingForShutdown?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Brings the window back from the Mini Mixer or the taskbar.</summary>
    public void BringToFront()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true; // reliably come to the front, then restore the user's choice
        Topmost = _viewModel.IsAlwaysOnTop;
        Focus();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsAlwaysOnTop):
                Topmost = _viewModel.IsAlwaysOnTop;
                break;
            case nameof(MainViewModel.IsFullscreen):
                ApplyFullscreen(_viewModel.IsFullscreen);
                break;
        }
    }

    /// <summary>
    /// Fullscreen = borderless window covering the whole monitor, taskbar included. Uses
    /// WindowStyle=None + Maximized (no frame), which Windows sizes to the current monitor.
    /// </summary>
    private void ApplyFullscreen(bool fullscreen)
    {
        if (fullscreen == _isFullscreenApplied)
        {
            return;
        }

        _isFullscreenApplied = fullscreen;
        if (fullscreen)
        {
            _stateBeforeFullscreen = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            WindowState = WindowState.Normal; // style changes only take effect from a normal state
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            SetCaptionHeight(0); // nothing to drag in fullscreen
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            SetCaptionHeight(CaptionHeight);
            WindowState = _stateBeforeFullscreen;
        }

        OnWindowStateChanged();
    }

    /// <summary>Replaces the WindowChrome (the instance from XAML may be frozen and cannot be edited).</summary>
    private void SetCaptionHeight(double height) =>
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = height,
            ResizeBorderThickness = new Thickness(height > 0 ? 6 : 0),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });

    private void OnWindowStateChanged()
    {
        if (WindowState == WindowState.Minimized && MinimizeToTray?.Invoke() == true)
        {
            Hide();
            HiddenToTray?.Invoke(this, EventArgs.Empty);
        }

        var maximized = WindowState == WindowState.Maximized;

        // A maximized WindowChrome window extends past the monitor edge by the resize border; compensate
        // (not needed in fullscreen, where the window has no frame at all).
        var t = SystemParameters.WindowResizeBorderThickness;
        Root.Margin = maximized && !_isFullscreenApplied
            ? new Thickness(t.Left + 4, t.Top + 4, t.Right + 4, t.Bottom + 4)
            : new Thickness(0);

        MaxRestoreIcon.Data = (System.Windows.Media.Geometry)FindResource(maximized ? "Icon.Restore" : "Icon.Maximize");
        MaxRestoreButton.SetResourceReference(ToolTipProperty, maximized ? "Caption.Restore" : "Caption.Maximize");
        UpdateMeters();
    }

    private void UpdateMeters() =>
        _viewModel.Mixer.SetMeterDemand(this, IsVisible && WindowState != WindowState.Minimized);

    /// <summary>First run only: centred on the primary monitor. Afterwards SetWindowPlacement takes over.</summary>
    private void ApplyFirstRunSize()
    {
        if (_settings.Window.Placement is not null)
        {
            return;
        }

        var work = SystemParameters.WorkArea;
        var placement = PlacementValidator.Validate(
            null,
            [new ScreenRect(work.Left, work.Top, work.Width, work.Height)],
            DefaultWidth,
            DefaultHeight,
            MinWidth,
            MinHeight);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = placement.Left;
        Top = placement.Top;
        Width = placement.Width;
        Height = placement.Height;
    }

    private void SavePlacement()
    {
        var placement = NativeWindowPlacement.Capture(this);
        if (placement is null)
        {
            return;
        }

        // In fullscreen the window is "maximized" by us; remember the state the user had before.
        if (_isFullscreenApplied)
        {
            placement.Maximized = _stateBeforeFullscreen == WindowState.Maximized;
        }

        _settings.Window.Placement = placement;
    }

    // =========================================================================== View flyout

    /// <summary>Right-aligns the flyout under whichever button opened it.</summary>
    private static CustomPopupPlacement[] PlaceFlyout(Size popupSize, Size targetSize, Point offset) =>
        [new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width + 8, targetSize.Height - 2), PopupPrimaryAxis.Horizontal)];

    private void OnImmersiveViewChecked(object sender, RoutedEventArgs e)
    {
        ViewPopup.PlacementTarget = ImmersiveViewButton;
        ViewPopup.IsOpen = true;
    }

    private void OnViewPopupClosed(object? sender, EventArgs e)
    {
        ImmersiveViewButton.IsChecked = false;
        ViewPopup.PlacementTarget = ViewButton;
    }

    // =========================================================================== Caption buttons

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestore(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
