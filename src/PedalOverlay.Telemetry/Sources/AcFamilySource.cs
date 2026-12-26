using PedalOverlay.Core;
using PedalOverlay.Telemetry.Layouts;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Assetto Corsa, ACC and AC EVO. All three share the physics page layout for the fields used here
/// (AC/ACC: <c>Local\acpmf_*</c>, AC EVO: <c>Local\acevo_pmf_*</c>). The graphics page starts with
/// packetId + status in all three.
/// </summary>
public sealed class AcFamilySource : SharedMemorySource
{
    private const int StatusOff = 0, StatusReplay = 1, StatusLive = 2, StatusPause = 3;

    private readonly string _prefix;
    private readonly bool _invertClutch;
    private SharedMemoryView? _physics, _graphics;
    private readonly FfbTracker _ffb = new();

    // Some builds report the ABS/TC *setting* in physics.abs/tc rather than activity. If the value is
    // non-zero while the pedal is released we stop trusting it as an activity signal.
    private bool _absFloatIsSetting, _tcFloatIsSetting;

    public AcFamilySource(GameId game, bool invertClutch)
        : base(game, Games.NameOf(game) + " shared memory")
    {
        _prefix = game == GameId.AssettoCorsaEvo ? @"Local\acevo_pmf_" : @"Local\acpmf_";
        _invertClutch = invertClutch;
    }

    protected override bool Open()
    {
        _physics = SharedMemoryView.TryOpen(_prefix + "physics", AcPhysicsLayout.MinSize);
        _graphics = SharedMemoryView.TryOpen(_prefix + "graphics", 8);
        return _physics is not null && _graphics is not null;
    }

    protected override void Close()
    {
        _physics?.Dispose();
        _graphics?.Dispose();
        _physics = _graphics = null;
    }

    protected override bool ReadOpen(ref InputFrame f)
    {
        var p = _physics!;
        int status = _graphics!.I32(AcPhysicsLayout.GraphicsStatus);
        if (status != StatusLive)
        {
            Status = SourceStatus.Idle;
            StatusDetail = status switch
            {
                StatusOff => "Connected. Waiting for you to go on track.",
                StatusReplay => "Connected. Replay is running.",
                StatusPause => "Connected. Game paused.",
                _ => "Connected.",
            };
            return false;
        }

        f.Throttle = InputFrame.Clamp01(p.F32(AcPhysicsLayout.gas));
        f.Brake = InputFrame.Clamp01(p.F32(AcPhysicsLayout.brake));
        float clutch = InputFrame.Clamp01(p.F32(AcPhysicsLayout.clutch));
        f.Clutch = _invertClutch ? 1f - clutch : clutch;
        // Normalized to the car's steering lock, not the wheel's rotation; see InputFrame.WheelSteering.
        f.Steering = InputFrame.ClampSigned(p.F32(AcPhysicsLayout.steerAngle));
        f.SteeringRangeDeg = 0;
        _ffb.Apply(p.F32(AcPhysicsLayout.finalFF), ref f);

        // AC gear encoding: 0 = R, 1 = N, 2 = 1st ...
        f.Gear = p.I32(AcPhysicsLayout.gear) - 1;
        f.HasGear = true;
        f.SpeedKmh = Math.Abs(p.F32(AcPhysicsLayout.speedKmh));
        f.HasSpeed = true;

        f.Abs = AidFrom(p.U32(AcPhysicsLayout.absInAction), p.F32(AcPhysicsLayout.abs), f.Brake, ref _absFloatIsSetting);
        f.Tc = AidFrom(p.U32(AcPhysicsLayout.tcinAction), p.F32(AcPhysicsLayout.tc), f.Throttle, ref _tcFloatIsSetting);

        Status = SourceStatus.Live;
        StatusDetail = null;
        return true;
    }


    private static AidActivity AidFrom(uint inActionBits, float level, float pedal, ref bool levelIsSetting)
    {
        // inAction is an int in AC/EVO and a float in some ACC docs; any non-zero bit pattern means active.
        if (inActionBits != 0) return AidActivity.Active;
        if (pedal < 0.01f && level > 0.001f) levelIsSetting = true;
        if (!levelIsSetting && level > 0.001f) return AidActivity.Active;
        return AidActivity.Inactive;
    }
}
