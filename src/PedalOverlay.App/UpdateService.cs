using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using PedalOverlay.Core;
using PedalOverlay.Core.Settings;
using Velopack;
using Velopack.Sources;

namespace PedalOverlay.App;

public enum UpdateState
{
    /// <summary>Running from a build folder or <c>dotnet run</c>: there is no installation to update.</summary>
    NotInstalled,
    Idle,
    Checking,
    UpToDate,
    Downloading,
    /// <summary>A new version is downloaded and is installed on exit or restart.</summary>
    Ready,
    Failed,
}

/// <summary>
/// Checks the GitHub releases for new versions (Velopack), downloads them in the background and installs
/// them when the app exits, or right away when the user restarts from the Updates page. Lives on the UI thread.
/// </summary>
public sealed class UpdateService : Observable, IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(4);
    private static readonly TimeSpan GameRetry = TimeSpan.FromMinutes(10);

    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly Func<bool> _gameRunning;
    private readonly UpdateManager? _manager;
    private readonly DispatcherTimer _timer;
    private VelopackAsset? _pending;
    private bool _applyStarted;

    private UpdateState _state;
    private int _progress;
    private string? _availableVersion, _error;
    private DateTime? _lastChecked;

    /// <summary>Raised once a new version has been downloaded.</summary>
    public event Action<string>? UpdateReady;

    public UpdateService(Dispatcher dispatcher, AppSettings settings, Func<bool> gameRunning)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _gameRunning = gameRunning;
        RepositoryUrl = typeof(UpdateService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value ?? "";

        try
        {
            if (RepositoryUrl.Length > 0)
            {
                var manager = new UpdateManager(new GithubSource(RepositoryUrl, null, false));
                if (manager.IsInstalled) _manager = manager;
            }
        }
        catch (Exception)
        {
            // Not an installed copy, or Velopack couldn't read its install; updates stay off.
        }

        CurrentVersion = _manager?.CurrentVersion?.ToString() ?? AssemblyVersion();
        _state = _manager is null ? UpdateState.NotInstalled : UpdateState.Idle;

        // A previous run may have downloaded an update that wasn't installed yet.
        if (_manager?.UpdatePendingRestart is { } pending)
        {
            _pending = pending;
            _availableVersion = pending.Version.ToString();
            _state = UpdateState.Ready;
        }

        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = FirstCheck };
        _timer.Tick += async (_, _) => await OnTimer();
        if (_manager is not null) _timer.Start();

        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.AutoUpdate) && _settings.AutoUpdate && _manager is not null)
                Reschedule(FirstCheck);
        };
    }

    public string RepositoryUrl { get; }
    public string ReleasesUrl => RepositoryUrl.Length > 0 ? RepositoryUrl.TrimEnd('/') + "/releases" : "";
    public string CurrentVersion { get; }
    public bool CanUpdate => _manager is not null;

    public UpdateState State
    {
        get => _state;
        private set
        {
            if (!Set(ref _state, value)) return;
            OnPropertyChanged(nameof(StatusText));
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsReady));
            OnPropertyChanged(nameof(CanCheck));
        }
    }

    public int Progress { get => _progress; private set { if (Set(ref _progress, value)) OnPropertyChanged(nameof(StatusText)); } }
    public string? AvailableVersion { get => _availableVersion; private set => Set(ref _availableVersion, value); }
    public DateTime? LastChecked { get => _lastChecked; private set { if (Set(ref _lastChecked, value)) OnPropertyChanged(nameof(StatusText)); } }
    public string? Error { get => _error; private set => Set(ref _error, value); }

    public bool IsBusy => State is UpdateState.Checking or UpdateState.Downloading;
    public bool IsReady => State == UpdateState.Ready;
    public bool CanCheck => CanUpdate && !IsBusy && !IsReady;

    public string StatusText => State switch
    {
        UpdateState.NotInstalled => "Updates work in the installed app",
        UpdateState.Checking => "Checking for updates…",
        UpdateState.Downloading => $"Downloading version {AvailableVersion}… {Progress}%",
        UpdateState.Ready => $"Version {AvailableVersion} is ready to install",
        UpdateState.UpToDate => "You're up to date" + Checked(),
        UpdateState.Failed => "Couldn't check for updates" + Checked(),
        _ => "Not checked yet",
    };

    private string Checked() => LastChecked is { } t ? $" · checked {t:HH:mm}" : "";

    /// <summary>Checks now and downloads a new version if there is one.</summary>
    public async Task CheckAsync()
    {
        if (_manager is null || IsBusy || IsReady) return;
        State = UpdateState.Checking;
        Error = null;
        try
        {
            var info = await _manager.CheckForUpdatesAsync();
            LastChecked = DateTime.Now;
            if (info is null)
            {
                State = UpdateState.UpToDate;
                return;
            }

            AvailableVersion = info.TargetFullRelease.Version.ToString();
            Progress = 0;
            State = UpdateState.Downloading;
            await _manager.DownloadUpdatesAsync(info, p => _dispatcher.BeginInvoke(() => Progress = p));
            _pending = info.TargetFullRelease;
            State = UpdateState.Ready;
            UpdateReady?.Invoke(AvailableVersion);
        }
        catch (Exception ex)
        {
            LastChecked = DateTime.Now;
            Error = ex.Message;
            State = UpdateState.Failed;
        }
    }

    /// <summary>Closes the app, installs the downloaded version and starts it again.</summary>
    public void RestartToUpdate()
    {
        if (_manager is null || _pending is null) return;
        try
        {
            _manager.WaitExitThenApplyUpdates(_pending, silent: false, restart: true);
            _applyStarted = true;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            State = UpdateState.Failed;
            return;
        }
        Application.Current.Shutdown();
    }

    /// <summary>Called on exit: installs a downloaded version once the app has closed, without restarting it.</summary>
    public void ApplyOnExit()
    {
        if (_manager is null || _pending is null || _applyStarted) return;
        try
        {
            _manager.WaitExitThenApplyUpdates(_pending, silent: true, restart: false);
            _applyStarted = true;
        }
        catch (Exception)
        {
            // Velopack also installs pending updates on the next start.
        }
    }

    public void OpenReleases()
    {
        if (ReleasesUrl.Length == 0) return;
        try { Process.Start(new ProcessStartInfo(ReleasesUrl) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    private async Task OnTimer()
    {
        if (!_settings.AutoUpdate || IsReady) { Reschedule(Interval); return; }
        // Don't take bandwidth while racing; try again a bit later.
        if (_gameRunning()) { Reschedule(GameRetry); return; }
        _timer.Stop();
        await CheckAsync();
        Reschedule(Interval);
    }

    private void Reschedule(TimeSpan delay)
    {
        _timer.Stop();
        _timer.Interval = delay;
        _timer.Start();
    }

    private static string AssemblyVersion()
    {
        var v = typeof(UpdateService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
        int plus = v.IndexOf('+'); // drop the commit hash the SDK appends
        return plus > 0 ? v[..plus] : v;
    }

    public void Dispose() => _timer.Stop();
}
