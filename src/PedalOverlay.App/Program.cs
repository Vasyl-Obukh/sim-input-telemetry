using Velopack;

namespace PedalOverlay.App;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        // Must run first: the installer and updater start the app with special arguments to run install,
        // update and uninstall hooks, and Run() handles those and exits. It also applies an update that was
        // downloaded but not installed yet.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
