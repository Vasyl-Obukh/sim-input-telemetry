using System.Diagnostics;

namespace PedalOverlay.Core;

/// <summary>Polls running processes and reports which supported game (if any) is running.</summary>
public sealed class GameDetector : IDisposable
{
    private readonly Timer _timer;
    private readonly object _lock = new();
    private GameId _current = GameId.None;

    public event Action<GameId>? GameChanged;

    private readonly TimeSpan _period;

    public GameDetector(TimeSpan? interval = null)
    {
        _period = interval ?? TimeSpan.FromSeconds(2);
        _timer = new Timer(_ => Poll(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Starts polling. Call after subscribing to <see cref="GameChanged"/>: a game that is already running is
    /// reported by the first poll, and only once.
    /// </summary>
    public void Start() => _timer.Change(TimeSpan.Zero, _period);

    public GameId Current
    {
        get { lock (_lock) return _current; }
    }

    /// <summary>For testing and manual overrides: finds the first running supported game.</summary>
    public static GameId Detect(Func<string, bool> isRunning)
    {
        foreach (var game in Games.All)
            foreach (var name in game.ProcessNames)
                if (isRunning(name))
                    return game.Id;
        return GameId.None;
    }

    private static bool IsProcessRunning(string name)
    {
        var procs = Process.GetProcessesByName(name);
        try
        {
            return procs.Length > 0;
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    private void Poll()
    {
        GameId detected;
        try
        {
            detected = Detect(IsProcessRunning);
        }
        catch
        {
            return;
        }

        bool changed;
        lock (_lock)
        {
            changed = detected != _current;
            _current = detected;
        }
        if (changed) GameChanged?.Invoke(detected);
    }

    public void Dispose() => _timer.Dispose();
}
