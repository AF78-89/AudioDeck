using System.ComponentModel;
using System.Windows;
using AudioDeck.App.Services;
using AudioDeck.App.ViewModels;
using AudioDeck.Core.Settings;

namespace AudioDeck.App;

public partial class MiniMixerWindow : Window
{
    private readonly MiniMixerViewModel _viewModel;
    private readonly MiniMixerSettings _settings;

    public MiniMixerWindow(MiniMixerViewModel viewModel, MiniMixerSettings settings)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _settings = settings;
        DataContext = viewModel;

        MaxHeight = Math.Max(MinHeight, SystemParameters.WorkArea.Height * 0.8);

        SourceInitialized += (_, _) =>
        {
            WindowEffects.Apply(this);
            NativeWindowPlacement.Restore(this, _settings.Placement);
        };
        Loaded += (_, _) =>
        {
            // Restoring the saved placement sets an explicit size, which turns SizeToContent off;
            // switch it back on so the height always follows the number of favourites.
            SizeToContent = SizeToContent.Height;
            if (_settings.Placement is null)
            {
                // First open: bottom-right corner of the primary work area.
                UpdateLayout();
                var work = SystemParameters.WorkArea;
                Left = work.Right - ActualWidth - 24;
                Top = work.Bottom - ActualHeight - 24;
            }
        };
        IsVisibleChanged += (_, _) => UpdateMeters();
        StateChanged += (_, _) => UpdateMeters();
        Closed += (_, _) => _viewModel.Mixer.SetMeterDemand(this, false);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (NativeWindowPlacement.Capture(this) is { } placement)
        {
            placement.Maximized = false;
            _settings.Placement = placement;
        }

        base.OnClosing(e);
    }

    private void UpdateMeters() =>
        _viewModel.Mixer.SetMeterDemand(this, IsVisible && WindowState != WindowState.Minimized);

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
