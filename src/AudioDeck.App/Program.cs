using AudioDeck.App.Services;

namespace AudioDeck.App;

/// <summary>
/// Custom entry point (App.xaml is compiled as a Page, not an ApplicationDefinition), so the
/// updater and the single-instance check run before WPF starts.
/// </summary>
public static class Program
{
    /// <summary>True when launched by "Start with Windows" (--minimized).</summary>
    public static bool StartedMinimized { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
#if !STEAM
        // Must be the very first call: handles Velopack install/update/uninstall hooks and may
        // exit the process immediately when it is launched by the installer or updater.
        Velopack.VelopackApp.Build().Run();
#endif
        if (!SingleInstance.TryAcquire())
        {
            // Already running (maybe hidden in the tray): bring it to the front and quit.
            SingleInstance.SignalExisting();
            return;
        }

        StartedMinimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
