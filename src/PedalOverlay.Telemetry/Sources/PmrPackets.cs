using System.Buffers.Binary;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Parser for Project Motor Racing's UDP telemetry. Packets are little-endian and tightly packed: a type byte,
/// a UInt16 version, then fields in order. Arrays (wheels, gears, sectors) are prefixed by a count byte and
/// strings by a length byte, so fields are read sequentially rather than at fixed offsets. Field order follows
/// Straight4's sample as ported in CrewChief (CrewChiefV4/PMR/UDPProtocol.cs).
/// </summary>
public static class PmrPackets
{
    public const byte TypeRaceInfo = 0, TypeParticipantRaceState = 1, TypeParticipantVehicleTelemetry = 2;
    public const ushort RaceStateVersion = 1, TelemetryVersion = 2;
    public const int WheelSize = 124;

    public readonly record struct RaceState(int VehicleId, bool IsPlayer);

    public readonly record struct Telemetry(
        int VehicleId, float Steering, float Throttle, float Brake, float Clutch, int Gear,
        float SpeedMs, bool AbsActive, bool TcActive);

    public static bool TryParseRaceState(ReadOnlySpan<byte> p, out RaceState state)
    {
        state = default;
        var r = new Reader(p);
        if (r.U8() != TypeParticipantRaceState || r.U16() != RaceStateVersion) return false;
        int id = r.I32();
        bool player = r.Bool();
        if (r.Failed) return false;
        state = new RaceState(id, player);
        return true;
    }

    public static bool TryParseTelemetry(ReadOnlySpan<byte> p, out Telemetry t)
    {
        t = default;
        var r = new Reader(p);
        if (r.U8() != TypeParticipantVehicleTelemetry || r.U16() != TelemetryVersion) return false;
        int id = r.I32();

        r.Skip(r.U8() * WheelSize);                    // wheels
        r.Skip(12 + 16 + 6 * 12);                       // chassis: position, rotation quat, 6 vectors
        float speed = r.F32();                          // overallSpeed (m/s)
        r.Skip(2 * 4);                                  // forwardSpeed, sideslip
        r.Skip(28 * 4);                                 // drivetrain floats
        r.Skip(4);                                      // starterActive, engineRunning, engineFanRunning, revLimiterActive
        bool tc = r.Bool();                             // tractionControlActive
        r.Skip(2);                                      // speedLimiterEnabled, speedLimiterActive
        r.Skip(r.U8() * 8);                             // gears: upshift/downshift rpm
        r.Skip(r.U8() * 4 + 4);                         // suspension loads, loadBias
        float steering = r.F32();
        float throttle = r.F32();
        float brake = r.F32();
        float clutch = r.F32();
        r.Skip(4);                                      // handbrake
        int gear = r.I32();
        r.Skip(5 * 4 + 2);                              // setup: 5 floats, absLevel, tcsLevel
        r.Skip(12 + 7 * 4);                             // general: centerOfGravity, steeringWheelAngle, 6 floats
        bool abs = r.Bool();
        if (r.Failed) return false;

        t = new Telemetry(id, steering, throttle, brake, clutch, gear, speed, abs, tc);
        return true;
    }

    /// <summary>Sequential little-endian reader that records overruns instead of throwing.</summary>
    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _pos;
        public bool Failed { get; private set; }

        private ReadOnlySpan<byte> Take(int n)
        {
            if (Failed || n < 0 || _pos + n > _data.Length)
            {
                Failed = true;
                return new byte[Math.Max(n, 0)];
            }
            var s = _data.Slice(_pos, n);
            _pos += n;
            return s;
        }

        public void Skip(int n) => Take(n);
        public byte U8() => Take(1)[0];
        public bool Bool() => U8() != 0;
        public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));
        public int I32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public float F32() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
    }
}
