using System.Buffers.Binary;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Minimal parser for the EA/Codemasters F1 UDP format (2023, 2024 and 2025 share the header and the
/// fields used here). All values are little-endian and packed.
/// </summary>
public static class F1Packets
{
    public const int HeaderSize = 29;
    public const byte PacketCarTelemetry = 6;
    public const int CarTelemetrySize = 60;
    public const int MaxCars = 22;

    public readonly record struct Header(ushort PacketFormat, byte PacketId, byte PlayerCarIndex);

    public readonly record struct CarTelemetry(float SpeedKmh, float Throttle, float Steer, float Brake, float Clutch, int Gear);

    public static bool TryParseHeader(ReadOnlySpan<byte> p, out Header header)
    {
        header = default;
        if (p.Length < HeaderSize) return false;
        ushort format = BinaryPrimitives.ReadUInt16LittleEndian(p);
        if (format is < 2023 or > 2099) return false;
        header = new Header(format, p[6], p[27]);
        return true;
    }

    public static bool TryParseCarTelemetry(ReadOnlySpan<byte> p, in Header h, out CarTelemetry t)
    {
        t = default;
        if (h.PacketId != PacketCarTelemetry || h.PlayerCarIndex >= MaxCars) return false;
        int o = HeaderSize + h.PlayerCarIndex * CarTelemetrySize;
        if (p.Length < o + CarTelemetrySize) return false;
        var c = p.Slice(o, CarTelemetrySize);
        t = new CarTelemetry(
            SpeedKmh: BinaryPrimitives.ReadUInt16LittleEndian(c),
            Throttle: BinaryPrimitives.ReadSingleLittleEndian(c[2..]),
            Steer: BinaryPrimitives.ReadSingleLittleEndian(c[6..]),
            Brake: BinaryPrimitives.ReadSingleLittleEndian(c[10..]),
            Clutch: c[14] / 100f,
            Gear: (sbyte)c[15]);
        return true;
    }

}
