using PedalOverlay.Core;

namespace PedalOverlay.Telemetry;

/// <summary>Base for shared-memory games: (re)opens the mapping lazily and rate-limits reconnect attempts.</summary>
public abstract class SharedMemorySource : ITelemetrySource
{
    private double _nextOpenAttempt = double.NegativeInfinity;

    protected SharedMemorySource(GameId game, string name)
    {
        Game = game;
        Name = name;
    }

    public GameId Game { get; }
    public string Name { get; }
    public SourceStatus Status { get; protected set; } = SourceStatus.Waiting;
    public string? StatusDetail { get; protected set; } = "Waiting for the game's shared memory.";

    /// <summary>Opens all mappings the source needs; return false if any is missing.</summary>
    protected abstract bool Open();

    protected abstract void Close();

    /// <summary>Reads one sample; only called while open.</summary>
    protected abstract bool ReadOpen(ref InputFrame frame);

    protected bool IsOpen { get; private set; }

    public bool TryRead(ref InputFrame frame)
    {
        if (!IsOpen)
        {
            double now = Clock.Now;
            if (now < _nextOpenAttempt) return false;
            _nextOpenAttempt = now + 1.0;
            if (!Open())
            {
                Close();
                Status = SourceStatus.Waiting;
                StatusDetail = Games.Get(Game)?.SetupHint;
                return false;
            }
            IsOpen = true;
        }

        try
        {
            return ReadOpen(ref frame);
        }
        catch (ArgumentOutOfRangeException)
        {
            Status = SourceStatus.Incompatible;
            StatusDetail = "The shared memory is smaller than expected. The game may have changed its format.";
            return false;
        }
    }

    public void Dispose()
    {
        Close();
        IsOpen = false;
        GC.SuppressFinalize(this);
    }
}
