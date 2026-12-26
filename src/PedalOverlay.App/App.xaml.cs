using System.Threading;
using System.Windows;
using Wpf.Ui.Appearance;
using WindowBackdropType = Wpf.Ui.Controls.WindowBackdropType;
using MessageBox = System.Windows.MessageBox;

namespace PedalOverlay.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppHost? _host;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\PedalOverlay.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("Pedal Overlay is already running. Look for its icon in the notification area.",
                "Pedal Overlay", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        // 1 ms timer resolution so the telemetry and render threads can sleep precisely.
        Native.timeBeginPeriod(1);

        bool minimized = e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        bool demo = e.Args.Contains("--demo", StringComparer.OrdinalIgnoreCase);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "Pedal Overlay error", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        // Fluent dark theme with the Windows accent color.
        ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.Mica, updateAccent: true);

        _host = new AppHost(Dispatcher, demo);
        if (!minimized) _host.ShowSettings();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        _host?.Updates.ApplyOnExit();
        Native.timeEndPeriod(1);
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
