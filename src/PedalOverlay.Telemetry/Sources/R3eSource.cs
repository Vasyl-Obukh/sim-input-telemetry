using PedalOverlay.Core;
using PedalOverlay.Telemetry.Layouts;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>RaceRoom (<c>$R3E</c>, layout from sector3studios/r3e-api r3e.h, packed to 1 byte).</summary>
public sealed class R3eSource : SharedMemorySource
{
    private const int AidCurrentlyActive = 5;
    private SharedMemoryView? _view;
    // RaceRoom documents steering_force_percentage as ±1 = full scale, pre-clamp.
    private readonly FfbTracker _ffb = new(knownNormalized: true);

    public R3eSource() : base(GameId.RaceRoom, "RaceRoom shared memory") { }

    protected override bool Open()
    {
        _view = SharedMemoryView.TryOpen("$R3E", R3eLayout.AidTc + 4);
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
        int major = v.I32(R3eLayout.VersionMajor);
        if (major != R3eLayout.ExpectedVersionMajor)
        {
            Status = major == 0 ? SourceStatus.Idle : SourceStatus.Incompatible;
            StatusDetail = major == 0
                ? "Connected. Waiting for the game to publish data."
                : $"RaceRoom shared memory version {major}, expected {R3eLayout.ExpectedVersionMajor}.";
            return false;
        }

        if (v.I32(R3eLayout.GameInMenus) != 0 || v.I32(R3eLayout.GamePaused) != 0 || v.I32(R3eLayout.GameInReplay) != 0)
        {
            Status = SourceStatus.Idle;
            StatusDetail = "Connected. Waiting for you to go on track.";
            return false;
        }

        float throttle = v.F32(R3eLayout.ThrottleRaw);
        if (throttle < 0f)
        {
            // -1 means "not available", e.g. while spectating.
            Status = SourceStatus.Idle;
            StatusDetail = "Connected. No player car.";
            return false;
        }

        f.Throttle = InputFrame.Clamp01(throttle);
        f.Brake = InputFrame.Clamp01(v.F32(R3eLayout.BrakeRaw));
        f.Clutch = InputFrame.Clamp01(v.F32(R3eLayout.ClutchRaw));
        f.Steering = InputFrame.ClampSigned(v.F32(R3eLayout.SteerInputRaw));
        int range = v.I32(R3eLayout.SteerWheelRangeDegrees);
        f.SteeringRangeDeg = range is > 45 and < 3000 ? range : 0;

        int gear = v.I32(R3eLayout.Gear);
        f.HasGear = gear >= -1;
        f.Gear = gear;
        f.SpeedKmh = Math.Abs(v.F32(R3eLayout.CarSpeed)) * 3.6f;
        f.HasSpeed = true;

        f.Abs = Aid(v.I32(R3eLayout.AidAbs));
        f.Tc = Aid(v.I32(R3eLayout.AidTc));
        _ffb.Apply((float)v.F64(R3eLayout.SteeringForcePercentage), ref f);

        Status = SourceStatus.Live;
        StatusDetail = null;
        return true;
    }

    private static AidActivity Aid(int value) => value switch
    {
        AidCurrentlyActive => AidActivity.Active,
        -1 => AidActivity.Unsupported,
        _ => AidActivity.Inactive,
    };
}
