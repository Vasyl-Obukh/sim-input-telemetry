using PedalOverlay.Core;

namespace PedalOverlay.Telemetry;

public enum SourceStatus
{
    /// <summary>The game's data channel isn't there yet (mapping missing, no UDP packets).</summary>
    Waiting,
    /// <summary>Connected, but not driving (menus, replay, paused).</summary>
    Idle,
    /// <summary>Delivering live driving data.</summary>
    Live,
    /// <summary>Connected but the data doesn't match the expected format (e.g. a game patch changed the layout).</summary>
    Incompatible,
}

/// <summary>One per game (plus DirectInput and the demo source). Called from the telemetry thread only.</summary>
public interface ITelemetrySource : IDisposable
{
    GameId Game { get; }
    string Name { get; }
    SourceStatus Status { get; }

    /// <summary>Human-readable detail for the current status, e.g. what setting to enable.</summary>
    string? StatusDetail { get; }

    /// <summary>Polls the source. Returns true and fills <paramref name="frame"/> when live data is available.</summary>
    bool TryRead(ref InputFrame frame);
}
