using PedalOverlay.Core;
using PedalOverlay.Telemetry.Layouts;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Le Mans Ultimate's built-in shared memory (<c>LMU_Data</c>, layout from the game's
/// Support\SharedMemoryInterface headers). No plugin DLL is required.
/// </summary>
public sealed class LmuSource : SharedMemorySource
{
    private const int MaxVehicles = 104;
    private SharedMemoryView? _view;
    private readonly FfbTracker _ffb = new();

    public LmuSource() : base(GameId.LeMansUltimate, "LMU shared memory") { }

    protected override bool Open()
    {
        _view = SharedMemoryView.TryOpen("LMU_Data", LmuLayout.TelemInfo + LmuLayout.TelemInfoSize);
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
        if (v.Capacity < LmuLayout.LayoutSize)
        {
            Status = SourceStatus.Incompatible;
            StatusDetail = $"LMU_Data is {v.Capacity} bytes, expected {LmuLayout.LayoutSize}. A game update may have changed the format.";
            return false;
        }

        bool hasVehicle = v.U8(LmuLayout.PlayerHasVehicle) != 0;
        int idx = v.U8(LmuLayout.PlayerVehicleIdx);
        int active = v.U8(LmuLayout.ActiveVehicles);
        if (!hasVehicle || idx >= MaxVehicles || idx >= Math.Max(active, 1))
        {
            Status = SourceStatus.Idle;
            StatusDetail = "Connected. Waiting for you to get in the car.";
            return false;
        }

        long t = LmuLayout.TelemInfo + (long)idx * LmuLayout.TelemInfoSize;
        f.Throttle = InputFrame.Clamp01((float)v.F64(t + LmuLayout.T_UnfilteredThrottle));
        f.Brake = InputFrame.Clamp01((float)v.F64(t + LmuLayout.T_UnfilteredBrake));
        f.Clutch = InputFrame.Clamp01((float)v.F64(t + LmuLayout.T_UnfilteredClutch));
        f.Steering = InputFrame.ClampSigned((float)v.F64(t + LmuLayout.T_UnfilteredSteering));

        float range = v.F32(t + LmuLayout.T_PhysicalSteeringWheelRange);
        f.SteeringRangeDeg = range is > 45f and < 3000f ? range : 0f;

        f.Gear = v.I32(t + LmuLayout.T_Gear);
        f.HasGear = true;

        double vx = v.F64(t + LmuLayout.T_LocalVel), vy = v.F64(t + LmuLayout.T_LocalVel + 8), vz = v.F64(t + LmuLayout.T_LocalVel + 16);
        f.SpeedKmh = (float)(Math.Sqrt(vx * vx + vy * vy + vz * vz) * 3.6);
        f.HasSpeed = true;

        f.Abs = v.U8(t + LmuLayout.T_AbsActive) != 0 ? AidActivity.Active : AidActivity.Inactive;
        f.Tc = v.U8(t + LmuLayout.T_TcActive) != 0 ? AidActivity.Active : AidActivity.Inactive;
        _ffb.Apply(v.F32(LmuLayout.FfbTorque), ref f);

        Status = SourceStatus.Live;
        StatusDetail = null;
        return true;
    }
}
