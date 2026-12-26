using System.Collections.Concurrent;
using PedalOverlay.Core;
using PedalOverlay.Core.Settings;
using PedalOverlay.Telemetry.Sources;

namespace PedalOverlay.Telemetry;

public sealed record HubStatus(GameId Game, string SourceName, SourceStatus Status, string? Detail, bool UsingFallback)
{
    public static readonly HubStatus Initial = new(GameId.None, "None", SourceStatus.Waiting, "Starting.", false);
}

/// <summary>
/// Owns the telemetry thread. Picks the source for the running game, falls back to DirectInput
/// when the game isn't delivering data, and pushes samples into <see cref="InputHistory"/>.
/// </summary>
public sealed class TelemetryHub : IDisposable
{
    private const int PollIntervalMs = 4; // ~250 Hz; needs timeBeginPeriod(1) for 1 ms sleep granularity

    private readonly AppSettings _settings;
    private readonly InputHistory _history;
    private readonly Thread _thread;
    private readonly ConcurrentQueue<Action> _work = new();
    private volatile bool _stop;
    private volatile GameId _requestedGame;
    private volatile bool _demo;
    private volatile bool _sourcesDirty;
    private volatile HubStatus _status = HubStatus.Initial;

    private ITelemetrySource? _gameSource;
    private DirectInputSource? _directInput;
    private double _nextDirectInputAttempt = double.NegativeInfinity;
    private readonly DemoSource _demoSource = new();

    public TelemetryHub(AppSettings settings, InputHistory history)
    {
        _settings = settings;
        _history = history;
        _thread = new Thread(Run) { IsBackground = true, Name = "Telemetry", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public HubStatus Status => _status;

    public bool DemoMode
    {
        get => _demo;
        set => _demo = value;
    }

    public void SetGame(GameId game) => _requestedGame = game;

    /// <summary>Recreate sources, e.g. after the F1 port or clutch inversion changed.</summary>
    public void InvalidateSources() => _sourcesDirty = true;

    /// <summary>Runs on the telemetry thread, where the DirectInput devices live.</summary>
    public Task<IReadOnlyList<AxisSnapshot>> SnapshotAxesAsync() =>
        Invoke(() => (IReadOnlyList<AxisSnapshot>)(EnsureDirectInput()?.SnapshotAll() ?? []));

    public Task<IReadOnlyList<GameController>> ListControllersAsync() =>
        Invoke(() => EnsureDirectInput()?.ListControllers() ?? []);

    private Task<T> Invoke<T>(Func<T> func)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() =>
        {
            try { tcs.SetResult(func()); }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        return tcs.Task;
    }

    private DirectInputSource? EnsureDirectInput()
    {
        if (_directInput is not null) return _directInput;
        if (Clock.Now < _nextDirectInputAttempt) return null;
        _nextDirectInputAttempt = Clock.Now + 5;
        try
        {
            _directInput = new DirectInputSource(_settings);
        }
        catch (Exception)
        {
            _directInput = null;
        }
        return _directInput;
    }

    private ITelemetrySource? CreateSource(GameId game) => game switch
    {
        GameId.AssettoCorsa or GameId.AssettoCorsaCompetizione or GameId.AssettoCorsaEvo =>
            new AcFamilySource(game, _settings.InvertClutchGames.Contains(game)),
        GameId.LeMansUltimate => new LmuSource(),
        _ when PCarsSource.Handles(game) => new PCarsSource(game),
        GameId.IRacing => new IRacingSource(),
        GameId.ProjectMotorRacing => new PmrUdpSource(),
        GameId.RaceRoom => new R3eSource(),
        GameId.F1_23 or GameId.F1_24 or GameId.F1_25 => new F1UdpSource(game, _settings.F1UdpPort),
        _ => null,
    };

    private void Run()
    {
        var frame = new InputFrame();
        GameId activeGame = GameId.None;

        while (!_stop)
        {
            while (_work.TryDequeue(out var job)) job();

            var wanted = _requestedGame;
            if (wanted != activeGame || _sourcesDirty)
            {
                _sourcesDirty = false;
                _gameSource?.Dispose();
                _gameSource = CreateSource(wanted);
                activeGame = wanted;
            }

            try
            {
                Tick(activeGame, ref frame);
            }
            catch (Exception ex)
            {
                _status = new HubStatus(activeGame, _gameSource?.Name ?? "None", SourceStatus.Incompatible, ex.Message, false);
            }

            Thread.Sleep(PollIntervalMs);
        }

        _gameSource?.Dispose();
        _directInput?.Dispose();
    }

    private void Tick(GameId game, ref InputFrame frame)
    {
        if (_demo)
        {
            if (_demoSource.TryRead(ref frame)) Push(ref frame);
            _status = new HubStatus(game, _demoSource.Name, SourceStatus.Live, _demoSource.StatusDetail, false);
            return;
        }

        // Fields only some sources fill.
        frame.HasFfb = false;
        frame.FfbClipping = false;
        frame.HasWheelSteering = false;

        if (_gameSource is not null)
        {
            bool got = _gameSource.TryRead(ref frame);
            if (got)
            {
                ReadPhysicalWheel(ref frame);
                Push(ref frame);
            }
            if (_gameSource.Status == SourceStatus.Live)
            {
                _status = new HubStatus(game, _gameSource.Name, SourceStatus.Live, _gameSource.StatusDetail, false);
                return;
            }
        }

        // Game isn't delivering data (or no supported game): use the wheel/pedals directly.
        string? gameDetail = _gameSource?.StatusDetail;
        var gameStatus = _gameSource?.Status ?? SourceStatus.Waiting;
        if (_settings.DirectInputFallback && EnsureDirectInput() is { } di && di.HasAnyBinding)
        {
            if (di.TryRead(ref frame)) Push(ref frame);
            string detail = _gameSource is null
                ? di.StatusDetail ?? "Reading your wheel and pedals directly."
                : $"{_gameSource.Name}: {gameDetail} Showing wheel and pedals directly meanwhile.";
            _status = new HubStatus(game, di.Name, di.Status, detail, true);
            return;
        }

        _status = _gameSource is null
            ? new HubStatus(game, "None", SourceStatus.Waiting,
                "No supported game running. Map your wheel and pedals in Settings to see input outside supported games.", false)
            : new HubStatus(game, _gameSource.Name, gameStatus, gameDetail, false);
    }

    /// <summary>Adds the real wheel position, so the wheel icon matches the wheel even where the game's steering doesn't.</summary>
    private void ReadPhysicalWheel(ref InputFrame frame)
    {
        if (!_settings.WheelFromDevice || EnsureDirectInput() is not { } di) return;
        if (di.TryReadWheel(out float wheel))
        {
            frame.WheelSteering = wheel;
            frame.HasWheelSteering = true;
        }
    }

    private void Push(ref InputFrame frame)
    {
        frame.Time = Clock.Now;
        _history.Add(frame);
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(2000);
    }
}
