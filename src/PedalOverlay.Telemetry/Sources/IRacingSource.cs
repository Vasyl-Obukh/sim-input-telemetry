using PedalOverlay.Core;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// iRacing's live telemetry (<c>Local\IRSDKMemMapFileName</c>, format from the iRacing SDK's irsdk_defines.h).
/// The mapping is self-describing: a header, a table of variable headers (name, type, offset), and a ring of
/// data rows. Variables are looked up by name, so they survive iRacing adding or moving fields.
/// </summary>
/// <remarks>
/// Conventions, checked against .ibt recordings: <c>SteeringWheelAngleMax</c> is the car's lock-to-lock range
/// (e.g. 566° for the 992 GT3 R), <c>SteeringWheelAngle</c> is positive to the left, and the raw clutch is
/// 1 with the pedal released.
/// </remarks>
public sealed class IRacingSource : SharedMemorySource
{
    public const string MapName = @"Local\IRSDKMemMapFileName";

    // irsdk_header
    public const int HeaderSize = 112;
    private const int HVer = 0, HStatus = 4, HNumVars = 24, HVarHeaderOffset = 28, HNumBuf = 32, HBufLen = 36, HVarBuf = 48;
    private const int VarBufSize = 16, MaxBufs = 4;
    // irsdk_varHeader
    public const int VarHeaderSize = 144;
    private const int VType = 0, VOffset = 4, VName = 16, NameLength = 32;
    private const int StatusConnected = 1;

    public enum VarType { Char = 0, Bool = 1, Int = 2, BitField = 3, Float = 4, Double = 5 }

    private readonly record struct Var(VarType Type, int Offset)
    {
        public static readonly Var Missing = new(VarType.Char, -1);
        public bool Exists => Offset >= 0;
    }

    private static readonly string[] Wanted =
    [
        "ThrottleRaw", "BrakeRaw", "ClutchRaw", "Throttle", "Brake", "Clutch", "SteeringWheelAngle", "SteeringWheelAngleMax",
        "Gear", "Speed", "BrakeABSactive", "SteeringWheelPctTorqueSign", "IsOnTrack", "IsReplayPlaying",
    ];

    private SharedMemoryView? _view;
    private Dictionary<string, Var>? _vars;
    private (int NumVars, int Offset, int BufLen) _varsKey;
    private int _lastTick = -1;
    private readonly FfbTracker _ffb = new(knownNormalized: true);

    public IRacingSource() : base(GameId.IRacing, "iRacing telemetry") { }

    protected override bool Open()
    {
        _view = SharedMemoryView.TryOpen(MapName, HeaderSize);
        _vars = null;
        _lastTick = -1;
        return _view is not null;
    }

    protected override void Close()
    {
        _view?.Dispose();
        _view = null;
        _vars = null;
    }

    protected override bool ReadOpen(ref InputFrame f)
    {
        var v = _view!;
        if ((v.I32(HStatus) & StatusConnected) == 0)
        {
            _vars = null;
            _lastTick = -1;
            Status = SourceStatus.Idle;
            StatusDetail = "Connected. Waiting for iRacing to load a session.";
            return false;
        }
        int ver = v.I32(HVer);
        if (ver != 2)
        {
            Status = SourceStatus.Incompatible;
            StatusDetail = $"iRacing telemetry version {ver}, expected 2.";
            return false;
        }

        var key = (v.I32(HNumVars), v.I32(HVarHeaderOffset), v.I32(HBufLen));
        if (_vars is null || key != _varsKey)
        {
            _vars = LoadVars(v, key.Item1, key.Item2);
            _varsKey = key;
        }

        // Newest row = highest tick count. Re-check the tick after reading so a row rewritten mid-read is retried.
        int numBuf = Math.Clamp(v.I32(HNumBuf), 1, MaxBufs);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            int latest = 0;
            for (int i = 1; i < numBuf; i++)
                if (v.I32(HVarBuf + i * VarBufSize) > v.I32(HVarBuf + latest * VarBufSize)) latest = i;
            int tickAt = HVarBuf + latest * VarBufSize;
            int tick = v.I32(tickAt);
            if (tick == _lastTick) return KeepStatus();
            int row = v.I32(tickAt + 4);

            bool onTrack = Bool(v, row, "IsOnTrack", true);
            bool replay = Bool(v, row, "IsReplayPlaying", false);
            ReadRow(v, row, ref f);

            if (v.I32(tickAt) != tick) continue;
            _lastTick = tick;

            if (!onTrack || replay)
            {
                Status = SourceStatus.Idle;
                StatusDetail = replay ? "Connected. Replay is running." : "Connected. Waiting for you to get in the car.";
                return false;
            }
            Status = SourceStatus.Live;
            StatusDetail = null;
            return true;
        }
        return KeepStatus();
    }

    /// <summary>No new row yet (iRacing writes at 60 Hz, we poll faster): keep the last status, push nothing.</summary>
    private bool KeepStatus()
    {
        if (Status is SourceStatus.Waiting) { Status = SourceStatus.Idle; StatusDetail = "Connected."; }
        return false;
    }

    private void ReadRow(SharedMemoryView v, int row, ref InputFrame f)
    {
        f.Throttle = InputFrame.Clamp01(Float(v, row, "ThrottleRaw", "Throttle"));
        f.Brake = InputFrame.Clamp01(Float(v, row, "BrakeRaw", "Brake"));
        // iRacing's clutch is 1 when engaged (pedal up).
        f.Clutch = InputFrame.Clamp01(1f - Float(v, row, "ClutchRaw", "Clutch", fallback: 1f));

        float angle = Float(v, row, "SteeringWheelAngle", null);
        float lockToLock = Float(v, row, "SteeringWheelAngleMax", null);
        if (lockToLock is > 0.5f and < 60f)
        {
            f.Steering = InputFrame.ClampSigned(-angle / (lockToLock / 2));
            f.SteeringRangeDeg = lockToLock * 180f / MathF.PI;
        }
        else
        {
            f.Steering = InputFrame.ClampSigned(-angle / (MathF.PI * 2.5f)); // assume 900°
            f.SteeringRangeDeg = 0;
        }

        f.Gear = (int)Float(v, row, "Gear", null);
        f.HasGear = Has("Gear");
        f.SpeedKmh = Float(v, row, "Speed", null) * 3.6f;
        f.HasSpeed = Has("Speed");
        f.Abs = Has("BrakeABSactive")
            ? (Bool(v, row, "BrakeABSactive", false) ? AidActivity.Active : AidActivity.Inactive)
            : AidActivity.Unsupported;
        f.Tc = AidActivity.Unsupported;

        // Signed fraction of the wheel's max torque; positive turns the wheel left like the angle, so flip it.
        if (Has("SteeringWheelPctTorqueSign"))
            _ffb.Apply(-Float(v, row, "SteeringWheelPctTorqueSign", null), ref f);
    }

    private bool Has(string name) => _vars!.GetValueOrDefault(name, Var.Missing).Exists;

    private float Float(SharedMemoryView v, int row, string name, string? alternative, float fallback = 0f)
    {
        var var = _vars!.GetValueOrDefault(name, Var.Missing);
        if (!var.Exists && alternative is not null) var = _vars!.GetValueOrDefault(alternative, Var.Missing);
        if (!var.Exists) return fallback;
        long at = row + var.Offset;
        return var.Type switch
        {
            VarType.Float => v.F32(at),
            VarType.Double => (float)v.F64(at),
            VarType.Int or VarType.BitField => v.I32(at),
            _ => v.U8(at),
        };
    }

    private bool Bool(SharedMemoryView v, int row, string name, bool fallback)
    {
        var var = _vars!.GetValueOrDefault(name, Var.Missing);
        if (!var.Exists) return fallback;
        return var.Type is VarType.Bool or VarType.Char ? v.U8(row + var.Offset) != 0 : Float(v, row, name, null) != 0;
    }

    private static Dictionary<string, Var> LoadVars(SharedMemoryView v, int numVars, int offset)
    {
        var vars = new Dictionary<string, Var>(StringComparer.Ordinal);
        Span<byte> name = stackalloc byte[NameLength];
        for (int i = 0; i < Math.Clamp(numVars, 0, 4096); i++)
        {
            long h = offset + (long)i * VarHeaderSize;
            int len = 0;
            for (; len < NameLength; len++)
            {
                name[len] = v.U8(h + VName + len);
                if (name[len] == 0) break;
            }
            string s = System.Text.Encoding.ASCII.GetString(name[..len]);
            if (Array.IndexOf(Wanted, s) >= 0)
                vars[s] = new Var((VarType)v.I32(h + VType), v.I32(h + VOffset));
        }
        return vars;
    }
}
