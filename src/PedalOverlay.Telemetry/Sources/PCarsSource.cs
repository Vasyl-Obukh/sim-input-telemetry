using PedalOverlay.Core;
using PedalOverlay.Telemetry.Layouts;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// The Slightly Mad Studios shared memory family. Automobilista 2, Project CARS 2 and Project CARS 3 write
/// <c>$pcars2$</c> (AMS2's SharedMemory.h; PC2/PC3 write version 9, AMS2 a later version that only appends fields).
/// Project CARS 1 writes <c>$pcars$</c> (version 5), which lacks <c>mNumSectors</c> and the sequence number,
/// so its fields from the lap times onward sit 4 bytes earlier.
/// </summary>
public sealed class PCarsSource : SharedMemorySource
{
    // GameState enum from SharedMemory.h (values 0-3 are the same in PC1).
    private const uint GameExited = 0, GameFrontEnd = 1, GameIngamePlaying = 2, GameIngamePaused = 3,
        GameIngameInMenuTimeTicking = 4, GameIngameRestarting = 5, GameIngameReplay = 6, GameFrontEndReplay = 7;

    /// <summary>First version with the PC2 layout and <c>mSequenceNumber</c>.</summary>
    private const uint Pc2Version = 9;

    private readonly bool _pc1;
    private SharedMemoryView? _view;

    public PCarsSource(GameId game) : base(game, $"{ShortName(game)} shared memory")
    {
        _pc1 = game == GameId.ProjectCars;
    }

    public static bool Handles(GameId game) =>
        game is GameId.Automobilista2 or GameId.ProjectCars or GameId.ProjectCars2 or GameId.ProjectCars3;

    private static string ShortName(GameId game) => game switch
    {
        GameId.Automobilista2 => "AMS2",
        GameId.ProjectCars => "Project CARS",
        GameId.ProjectCars2 => "Project CARS 2",
        GameId.ProjectCars3 => "Project CARS 3",
        _ => Games.NameOf(game),
    };

    protected override bool Open()
    {
        _view = _pc1
            ? SharedMemoryView.TryOpen("$pcars$", PCars1Layout.MinSize)
            : SharedMemoryView.TryOpen("$pcars2$", Ams2Layout.SequenceNumber + 4);
        return _view is not null;
    }

    protected override void Close()
    {
        _view?.Dispose();
        _view = null;
    }

    protected override bool ReadOpen(ref InputFrame f)
    {
        var v = _view!;
        uint version = v.U32(Ams2Layout.Version);
        bool compatible = _pc1 ? version == PCars1Layout.ExpectedVersion : version >= Pc2Version;
        if (!compatible)
        {
            Status = SourceStatus.Incompatible;
            StatusDetail = version == 0
                ? Games.Get(Game)?.SetupHint
                : _pc1
                    ? $"Shared memory version {version}, expected {PCars1Layout.ExpectedVersion}."
                    : $"Shared memory version {version}, expected {Pc2Version} or newer. Set Shared Memory to \"Project CARS 2\" in the game.";
            return false;
        }

        uint state = v.U32(Ams2Layout.GameState);
        if (state is not (GameIngamePlaying or GameIngameInMenuTimeTicking))
        {
            Status = SourceStatus.Idle;
            StatusDetail = state switch
            {
                GameIngamePaused => "Connected. Game paused.",
                GameIngameReplay or GameFrontEndReplay => "Connected. Replay is running.",
                GameIngameRestarting => "Connected. Session restarting.",
                GameExited or GameFrontEnd => "Connected. Waiting for you to go on track.",
                _ => "Connected.",
            };
            return false;
        }

        if (_pc1)
        {
            // No sequence number in PC1: a torn read would only cause a one-frame blip.
            Read(v, ref f, PCars1Layout.Speed, PCars1Layout.Gear, PCars1Layout.AntiLockActive);
        }
        else
        {
            // The game bumps the sequence number before and after writing (odd = mid-write). Retry a few times
            // to avoid a torn read; a torn sample would only cause a one-frame blip anyway.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                uint seq = v.U32(Ams2Layout.SequenceNumber);
                if ((seq & 1) != 0) { Thread.SpinWait(50); continue; }
                Read(v, ref f, Ams2Layout.Speed, Ams2Layout.Gear, Ams2Layout.AntiLockActive);
                if (v.U32(Ams2Layout.SequenceNumber) == seq) break;
            }
        }

        Status = SourceStatus.Live;
        StatusDetail = null;
        return true;
    }

    private static void Read(SharedMemoryView v, ref InputFrame f, int speed, int gear, int abs)
    {
        // The unfiltered inputs sit at the same offsets in both layouts.
        f.Throttle = InputFrame.Clamp01(v.F32(Ams2Layout.UnfilteredThrottle));
        f.Brake = InputFrame.Clamp01(v.F32(Ams2Layout.UnfilteredBrake));
        f.Clutch = InputFrame.Clamp01(v.F32(Ams2Layout.UnfilteredClutch));
        f.Steering = InputFrame.ClampSigned(v.F32(Ams2Layout.UnfilteredSteering));
        f.SteeringRangeDeg = 0;
        f.Gear = v.I32(gear);
        f.HasGear = true;
        f.SpeedKmh = v.F32(speed) * 3.6f;
        f.HasSpeed = true;
        f.Abs = v.U8(abs) != 0 ? AidActivity.Active : AidActivity.Inactive;
        f.Tc = AidActivity.Unsupported;
    }
}
