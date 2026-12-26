namespace PedalOverlay.Core;

/// <summary>ABS / TC activity as reported for a single sample.</summary>
public enum AidActivity : byte
{
    /// <summary>The source does not report this aid at all.</summary>
    Unsupported = 0,
    Inactive = 1,
    Active = 2,
}

/// <summary>
/// One normalized input sample. Every telemetry source converts its game-specific data into this shape.
/// </summary>
public struct InputFrame
{
    /// <summary>Monotonic timestamp in seconds (see <see cref="Clock"/>).</summary>
    public double Time;

    /// <summary>0..1</summary>
    public float Throttle;
    /// <summary>0..1</summary>
    public float Brake;
    /// <summary>0..1, 1 = pedal fully pressed.</summary>
    public float Clutch;
    /// <summary>-1 (full left) .. 1 (full right).</summary>
    public float Steering;

    /// <summary>Lock-to-lock wheel rotation reported by the game in degrees; 0 when unknown.</summary>
    public float SteeringRangeDeg;

    /// <summary>
    /// Physical wheel position read from the wheelbase itself: -1..1 across the base's rotation.
    /// Unlike <see cref="Steering"/>, which some games (AC, ACC) normalize to the car's steering lock,
    /// this always matches the real wheel. Only valid when <see cref="HasWheelSteering"/>.
    /// </summary>
    public float WheelSteering;
    public bool HasWheelSteering;

    /// <summary>Force-feedback output, -1..1 of full scale. Only valid when <see cref="HasFfb"/>.</summary>
    public float Ffb;
    public bool HasFfb;
    /// <summary>The FFB output is at or past full scale, i.e. the wheel is clipping.</summary>
    public bool FfbClipping;

    /// <summary>-1 reverse, 0 neutral, 1+ forward. Only valid when <see cref="HasGear"/>.</summary>
    public int Gear;
    public bool HasGear;

    /// <summary>km/h. Only valid when <see cref="HasSpeed"/>.</summary>
    public float SpeedKmh;
    public bool HasSpeed;

    public AidActivity Abs;
    public AidActivity Tc;

    public readonly bool AbsOn => Abs == AidActivity.Active;
    public readonly bool TcOn => Tc == AidActivity.Active;

    public static float Clamp01(float v) => float.IsNaN(v) ? 0f : Math.Clamp(v, 0f, 1f);
    public static float ClampSigned(float v) => float.IsNaN(v) ? 0f : Math.Clamp(v, -1f, 1f);
}
