using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Core.Settings;
using PedalOverlay.Telemetry;
using PedalOverlay.VR;

namespace PedalOverlay.App;

/// <summary>Composition root: creates the services and connects them. Lives on the UI thread.</summary>
public sealed class AppHost : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _uiTimer;
    private readonly ChangeTracker _autosave;
    private SettingsWindow? _settingsWindow;

    public ProfileStore Store { get; }
    public AppSettings Settings { get; }
    public ProfileManager Profiles { get; }
    public InputHistory History { get; } = new(16384);
    public TelemetryHub Hub { get; }
    public GameDetector Detector { get; }
    public OverlayState State { get; } = new();
    public VrOverlayHost Vr { get; } = new();
    public DesktopFrameSink Sink { get; }
    /// <summary>Frames for the settings window preview (shows a demo lap while no game is running).</summary>
    public DesktopFrameSink PreviewSink { get; }
    public RenderLoop Render { get; }
    public HotkeyManager Hotkeys { get; }
    public TrayIcon Tray { get; }
    public DesktopOverlayWindow DesktopWindow { get; }
    public UpdateService Updates { get; }

    public AppHost(Dispatcher dispatcher, bool demo)
    {
        _dispatcher = dispatcher;
        Store = new ProfileStore();
        Settings = Store.LoadSettings();
        Profiles = new ProfileManager(Store);

        _autosave = new ChangeTracker(SaveObject, TimeSpan.FromSeconds(1));
        foreach (var p in Profiles.Profiles) _autosave.Watch(p);
        _autosave.Watch(Settings);
        Profiles.Profiles.CollectionChanged += (_, e) =>
        {
            foreach (var p in e.NewItems?.OfType<Profile>() ?? []) _autosave.Watch(p);
        };

        Hub = new TelemetryHub(Settings, History) { DemoMode = demo };
        Sink = new DesktopFrameSink(dispatcher);
        PreviewSink = new DesktopFrameSink(dispatcher);
        DesktopWindow = new DesktopOverlayWindow(Sink);
        DesktopWindow.Bind(Profiles.Active.Desktop);

        Vr.ManifestPath = WriteVrManifest();
        Vr.AutoLaunchRequested = Settings.StartWithSteamVr;
        Render = new RenderLoop(History, Profiles, State, Vr, Sink, PreviewSink, Hub);

        Hotkeys = new HotkeyManager();
        Hotkeys.RegisterGlobal(Settings.Hotkeys);
        Hotkeys.Global += OnGlobalHotkey;
        Hotkeys.Edit += OnEditKey;

        Tray = new TrayIcon(() => Profiles.Profiles
            .Select(p => (p.Name, ReferenceEquals(p, Profiles.Active), (Action)(() => Profiles.Activate(p))))
            .ToList());
        Tray.OpenSettings += ShowSettings;
        Tray.ToggleEdit += ToggleEdit;
        Tray.ToggleVisible += ToggleVisible;
        Tray.Exit += () => Application.Current.Shutdown();

        Profiles.ActiveChanged += OnActiveProfileChanged;

        Detector = new GameDetector();
        Updates = new UpdateService(dispatcher, Settings, () => Detector.Current != GameId.None);
        Updates.UpdateReady += version =>
        {
            Tray.SetUpdateReady(version);
            // No pop-up in the middle of a race; the tray menu and the Updates page show it too.
            if (Detector.Current == GameId.None)
                Tray.Notify($"Pedal Overlay {version} is ready",
                    "It's installed when you exit the app. Or restart now from the tray menu or Settings › Updates.");
        };
        if (Updates.IsReady && Updates.AvailableVersion is { } ready) Tray.SetUpdateReady(ready);
        Tray.RestartToUpdate += Updates.RestartToUpdate;

        Detector.GameChanged += game => _dispatcher.BeginInvoke(() => OnGameChanged(game));
        Detector.Start();

        _uiTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
        _uiTimer.Tick += (_, _) => UpdateUi();
        _uiTimer.Start();
    }

    public event Action? StatusChanged;

    private void OnGameChanged(GameId game)
    {
        if (State.EditMode) ToggleEdit(); // save placement before switching profiles
        Hub.SetGame(game);
        Profiles.OnGameChanged(game);
    }

    private void OnActiveProfileChanged(Profile profile)
    {
        DesktopWindow.Bind(profile.Desktop);
        StatusChanged?.Invoke();
    }

    private void OnGlobalHotkey(GlobalAction action)
    {
        switch (action)
        {
            case GlobalAction.ToggleEdit: ToggleEdit(); break;
            case GlobalAction.ToggleVisible: ToggleVisible(); break;
            case GlobalAction.NextProfile: Profiles.ActivateNext(); break;
        }
    }

    public void ToggleVisible()
    {
        State.Visible = !State.Visible;
        UpdateUi();
    }

    public void ToggleEdit()
    {
        bool edit = !State.EditMode;
        if (edit)
        {
            State.EditTarget = State.VrConnected && Profiles.Active.Vr.Enabled ? EditTarget.Vr : EditTarget.Desktop;
            State.Visible = true;
            State.EditHint = EditHints.Build(Settings.Hotkeys, State.EditTarget);
        }
        State.EditMode = edit;
        Hotkeys.SetEditKeys(edit, Settings.Hotkeys);
        DesktopWindow.SetEditMode(edit && State.EditTarget == EditTarget.Desktop);
        if (!edit)
        {
            _autosave.Flush();
            Profiles.Save(Profiles.Active);
        }
        UpdateUi();
    }

    private void OnEditKey(EditAction action, bool fine)
    {
        if (!State.EditMode) return;
        var p = Profiles.Active;
        if (State.EditTarget == EditTarget.Vr) PlacementEditor.Apply(p.Vr, action, fine);
        else PlacementEditor.Apply(p.Desktop, action, fine);
    }

    /// <summary>Releases all hotkeys while a hotkey field in Settings is capturing keys.</summary>
    public void SuspendHotkeys() => Hotkeys.UnregisterAll();

    public void ReapplyHotkeys()
    {
        Hotkeys.RegisterGlobal(Settings.Hotkeys);
        if (State.EditMode)
        {
            Hotkeys.SetEditKeys(true, Settings.Hotkeys);
            State.EditHint = EditHints.Build(Settings.Hotkeys, State.EditTarget);
        }
    }

    public void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }
        _settingsWindow.Show();
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    /// <summary>Whether the desktop window should currently be on screen.</summary>
    private bool DesktopShouldShow()
    {
        var p = Profiles.Active;
        if (!State.Visible || !p.Desktop.Enabled) return false;
        if (State.EditMode && State.EditTarget == EditTarget.Desktop) return true;
        return !State.VrConnected || Settings.DesktopOverlayInVr;
    }

    private void UpdateUi()
    {
        bool showDesktop = DesktopShouldShow();
        if (showDesktop && !DesktopWindow.IsVisible) DesktopWindow.Show();
        else if (!showDesktop && DesktopWindow.IsVisible) DesktopWindow.Hide();

        Sink.Wanted = showDesktop;
        Sink.PixelScale = (float)Sink.DpiScale;
        PreviewSink.Wanted = _settingsWindow?.PreviewVisible == true;

        var s = Hub.Status;
        Tray.Update(State.EditMode, State.Visible,
            $"Pedal Overlay · {Profiles.Active.Name} · {s.SourceName}: {s.Status}",
            Settings.Hotkeys.ToggleEdit, Settings.Hotkeys.ToggleVisible);
        StatusChanged?.Invoke();
    }

    private void SaveObject(object root)
    {
        try
        {
            switch (root)
            {
                // A profile deleted after a change is still queued; don't write its file back.
                case Profile p when Profiles.Profiles.Contains(p): Store.Save(p); break;
                case AppSettings s: Store.SaveSettings(s); break;
            }
        }
        catch (IOException)
        {
            // Retry on the next change; never crash because a file was locked.
        }
    }

    /// <summary>SteamVR manifest so the app can start with SteamVR (enabled from Settings).</summary>
    private static string? WriteVrManifest()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null) return null;
            var path = Path.Combine(AppContext.BaseDirectory, "pedaloverlay.vrmanifest");
            var manifest = new
            {
                source = "builtin",
                applications = new[]
                {
                    new Dictionary<string, object>
                    {
                        ["app_key"] = VrOverlayHost.AppKey,
                        ["launch_type"] = "binary",
                        ["binary_path_windows"] = Path.GetFileName(exe),
                        ["arguments"] = "--minimized",
                        ["is_dashboard_overlay"] = true,
                        ["strings"] = new Dictionary<string, object>
                        {
                            ["en_us"] = new { name = "Pedal Overlay", description = "Pedal and wheel input widget for sim racing" },
                        },
                    },
                },
            };
            File.WriteAllText(path, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
            return path;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _uiTimer.Stop();
        _autosave.Flush();
        Profiles.SaveAll();
        Store.SaveSettings(Settings);
        Detector.Dispose();
        Render.Dispose();
        Hub.Dispose();
        Hotkeys.Dispose();
        Updates.Dispose();
        Tray.Dispose();
    }
}
