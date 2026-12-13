namespace AudioDeck.App;

/// <summary>
/// Custom entry point (App.xaml is compiled as a Page, not an ApplicationDefinition), so the
/// updater can run before WPF starts.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
#if !STEAM
        // Must be the very first call: handles Velopack install/update/uninstall hooks and may
        // exit the process immediately when it is launched by the installer or updater.
        Velopack.VelopackApp.Build().Run();
#endif
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
