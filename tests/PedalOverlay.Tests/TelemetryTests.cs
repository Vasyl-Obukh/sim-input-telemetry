using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using PedalOverlay.Core;
using PedalOverlay.Telemetry;
using PedalOverlay.Telemetry.Layouts;
using PedalOverlay.Telemetry.Sources;

namespace PedalOverlay.Tests;

public class F1PacketTests
{
    private static byte[] Header(byte packetId, byte playerIdx, int totalSize, ushort format = 2025)
    {
        var p = new byte[totalSize];
        BinaryPrimitives.WriteUInt16LittleEndian(p, format);
        p[6] = packetId;
        p[27] = playerIdx;
        return p;
    }

    [Fact]
    public void Parses_player_car_telemetry()
    {
        var p = Header(F1Packets.PacketCarTelemetry, playerIdx: 3, totalSize: F1Packets.HeaderSize + 22 * 60 + 3);
        int o = F1Packets.HeaderSize + 3 * 60;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(o), 287);
        BinaryPrimitives.WriteSingleLittleEndian(p.AsSpan(o + 2), 0.75f);
        BinaryPrimitives.WriteSingleLittleEndian(p.AsSpan(o + 6), -0.25f);
        BinaryPrimitives.WriteSingleLittleEndian(p.AsSpan(o + 10), 0.5f);
        p[o + 14] = 40;
        p[o + 15] = unchecked((byte)(sbyte)-1);

        Assert.True(F1Packets.TryParseHeader(p, out var h));
        Assert.True(F1Packets.TryParseCarTelemetry(p, h, out var t));
        Assert.Equal(287f, t.SpeedKmh);
        Assert.Equal(0.75f, t.Throttle);
        Assert.Equal(-0.25f, t.Steer);
        Assert.Equal(0.5f, t.Brake);
        Assert.Equal(0.4f, t.Clutch, 3);
        Assert.Equal(-1, t.Gear);
    }

    [Fact]
    public void Rejects_old_formats_and_short_packets()
    {
        Assert.False(F1Packets.TryParseHeader(Header(6, 0, 40, format: 2022), out _));
        Assert.False(F1Packets.TryParseHeader(new byte[10], out _));
        var shortPacket = Header(F1Packets.PacketCarTelemetry, 21, F1Packets.HeaderSize + 100);
        Assert.True(F1Packets.TryParseHeader(shortPacket, out var h));
        Assert.False(F1Packets.TryParseCarTelemetry(shortPacket, h, out _));
    }
}

/// <summary>
/// Creates the games' named mappings with synthetic values at the generated offsets and checks the
/// sources read them back. Skips a game if the real game happens to be running (the name is taken).
/// </summary>
public class SharedMemorySourceTests
{
    private static MemoryMappedFile? Create(string name, long size)
    {
        try { return MemoryMappedFile.CreateNew(name, size); }
        catch (IOException) { return null; }
    }

    [Fact]
    public void Reads_ac_family_physics()
    {
        using var phys = Create(@"Local\acevo_pmf_physics", 4096);
        using var gfx = Create(@"Local\acevo_pmf_graphics", 4096);
        if (phys is null || gfx is null) return;
        using (var a = phys.CreateViewAccessor())
        {
            a.Write(AcPhysicsLayout.gas, 0.8f);
            a.Write(AcPhysicsLayout.brake, 0.3f);
            a.Write(AcPhysicsLayout.clutch, 0.1f);
            a.Write(AcPhysicsLayout.steerAngle, -0.5f);
            a.Write(AcPhysicsLayout.gear, 4); // 3rd
            a.Write(AcPhysicsLayout.speedKmh, 123f);
            a.Write(AcPhysicsLayout.absInAction, 1);
            a.Write(AcPhysicsLayout.finalFF, -1f);
        }
        using (var g = gfx.CreateViewAccessor()) g.Write(AcPhysicsLayout.GraphicsStatus, 2);

        using var src = new AcFamilySource(GameId.AssettoCorsaEvo, invertClutch: false);
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f));
        Assert.Equal(0.8f, f.Throttle);
        Assert.Equal(0.3f, f.Brake);
        Assert.Equal(0.1f, f.Clutch);
        Assert.Equal(-0.5f, f.Steering);
        Assert.True(f.HasFfb);
        Assert.Equal(-1f, f.Ffb);
        Assert.True(f.FfbClipping);
        Assert.Equal(3, f.Gear);
        Assert.Equal(123f, f.SpeedKmh);
        Assert.Equal(AidActivity.Active, f.Abs);
    }

    [Fact]
    public void Ac_abs_level_is_ignored_when_it_is_a_setting()
    {
        using var phys = Create(@"Local\acpmf_physics", 4096);
        using var gfx = Create(@"Local\acpmf_graphics", 4096);
        if (phys is null || gfx is null) return;
        using var a = phys.CreateViewAccessor();
        using (var g = gfx.CreateViewAccessor()) g.Write(AcPhysicsLayout.GraphicsStatus, 2);
        a.Write(AcPhysicsLayout.abs, 0.5f); // non-zero while not braking: this is a setting, not activity
        a.Write(AcPhysicsLayout.brake, 0f);

        using var src = new AcFamilySource(GameId.AssettoCorsa, invertClutch: true);
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f));
        a.Write(AcPhysicsLayout.brake, 0.9f);
        Assert.True(src.TryRead(ref f));
        Assert.Equal(AidActivity.Inactive, f.Abs);
        Assert.Equal(1f, f.Clutch); // clutch 0 inverted -> pedal fully pressed
    }

    [Fact]
    public void Reads_lmu_player_vehicle()
    {
        using var mmf = Create("LMU_Data", LmuLayout.LayoutSize);
        if (mmf is null) return;
        using (var a = mmf.CreateViewAccessor())
        {
            a.Write(LmuLayout.ActiveVehicles, (byte)3);
            a.Write(LmuLayout.PlayerVehicleIdx, (byte)2);
            a.Write(LmuLayout.PlayerHasVehicle, (byte)1);
            long t = LmuLayout.TelemInfo + 2L * LmuLayout.TelemInfoSize;
            a.Write(t + LmuLayout.T_UnfilteredThrottle, 0.6);
            a.Write(t + LmuLayout.T_UnfilteredBrake, 0.2);
            a.Write(t + LmuLayout.T_UnfilteredSteering, 0.1);
            a.Write(t + LmuLayout.T_Gear, 5);
            a.Write(t + LmuLayout.T_LocalVel + 16, -50.0); // 50 m/s forward
            a.Write(t + LmuLayout.T_PhysicalSteeringWheelRange, 540f);
            a.Write(t + LmuLayout.T_AbsActive, (byte)1);
            a.Write(LmuLayout.FfbTorque, 0.4f);
        }

        using var src = new LmuSource();
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f));
        Assert.Equal(0.6f, f.Throttle, 5);
        Assert.Equal(0.2f, f.Brake, 5);
        Assert.Equal(5, f.Gear);
        Assert.Equal(180f, f.SpeedKmh, 2);
        Assert.Equal(540f, f.SteeringRangeDeg);
        Assert.True(f.HasFfb);
        Assert.Equal(0.4f, f.Ffb, 5);
        Assert.False(f.FfbClipping);
        Assert.Equal(AidActivity.Active, f.Abs);
    }

    [Fact]
    public void Reads_ams2_when_driving()
    {
        using var mmf = Create("$pcars2$", Ams2Layout.Size);
        if (mmf is null) return;
        using var a = mmf.CreateViewAccessor();
        a.Write(Ams2Layout.Version, (uint)Ams2Layout.ExpectedVersion);
        a.Write(Ams2Layout.GameState, 1u); // front end
        a.Write(Ams2Layout.UnfilteredBrake, 0.7f);
        a.Write(Ams2Layout.Gear, 2);
        a.Write(Ams2Layout.AntiLockActive, (byte)1);

        using var src = new PCarsSource(GameId.Automobilista2);
        var f = new InputFrame();
        Assert.False(src.TryRead(ref f));
        Assert.Equal(PedalOverlay.Telemetry.SourceStatus.Idle, src.Status);

        a.Write(Ams2Layout.GameState, 2u); // playing
        Assert.True(src.TryRead(ref f));
        Assert.Equal(0.7f, f.Brake);
        Assert.Equal(2, f.Gear);
        Assert.Equal(AidActivity.Active, f.Abs);
    }

    [Fact]
    public void Reads_r3e_raw_inputs()
    {
        using var mmf = Create("$R3E", R3eLayout.Size);
        if (mmf is null) return;
        using (var a = mmf.CreateViewAccessor())
        {
            a.Write(R3eLayout.VersionMajor, R3eLayout.ExpectedVersionMajor);
            a.Write(R3eLayout.ThrottleRaw, 1f);
            a.Write(R3eLayout.BrakeRaw, 0.25f);
            a.Write(R3eLayout.SteerInputRaw, 0.5f);
            a.Write(R3eLayout.SteerWheelRangeDegrees, 720);
            a.Write(R3eLayout.Gear, 0);
            a.Write(R3eLayout.AidAbs, 5);
            a.Write(R3eLayout.AidTc, 1);
            a.Write(R3eLayout.SteeringForcePercentage, 4.0); // past full scale: clipping, not "unnormalized"
        }

        using var src = new R3eSource();
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f), $"{src.Status}: {src.StatusDetail}");
        Assert.Equal(1f, f.Throttle);
        Assert.Equal(0.25f, f.Brake);
        Assert.Equal(720f, f.SteeringRangeDeg);
        Assert.Equal(1f, f.Ffb);
        Assert.True(f.FfbClipping);
        Assert.Equal(0, f.Gear);
        Assert.Equal(AidActivity.Active, f.Abs);
        Assert.Equal(AidActivity.Inactive, f.Tc);
    }

    [Fact]
    public void Reads_project_cars_2_format_from_version_9()
    {
        using var mmf = Create("$pcars2$", Ams2Layout.SequenceNumber + 4);
        if (mmf is null) return;
        using var a = mmf.CreateViewAccessor();
        a.Write(Ams2Layout.Version, 9u);
        a.Write(Ams2Layout.GameState, 2u);
        a.Write(Ams2Layout.UnfilteredThrottle, 0.5f);
        a.Write(Ams2Layout.UnfilteredSteering, -0.25f);
        a.Write(Ams2Layout.Speed, 10f);

        using var src = new PCarsSource(GameId.ProjectCars2);
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f), $"{src.Status}: {src.StatusDetail}");
        Assert.Equal(0.5f, f.Throttle);
        Assert.Equal(-0.25f, f.Steering);
        Assert.Equal(36f, f.SpeedKmh, 3);

        a.Write(Ams2Layout.Version, 5u);
        Assert.False(src.TryRead(ref f));
        Assert.Equal(SourceStatus.Incompatible, src.Status);
    }

    [Fact]
    public void Reads_project_cars_1_layout()
    {
        using var mmf = Create("$pcars$", 7316);
        if (mmf is null) return;
        using var a = mmf.CreateViewAccessor();
        a.Write(PCars1Layout.Version, (uint)PCars1Layout.ExpectedVersion);
        a.Write(PCars1Layout.GameState, 2u);
        a.Write(PCars1Layout.UnfilteredBrake, 0.8f);
        a.Write(PCars1Layout.UnfilteredClutch, 1f);
        a.Write(PCars1Layout.Speed, 50f);
        a.Write(PCars1Layout.Gear, 4);
        a.Write(PCars1Layout.AntiLockActive, (byte)1);

        using var src = new PCarsSource(GameId.ProjectCars);
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f), $"{src.Status}: {src.StatusDetail}");
        Assert.Equal(0.8f, f.Brake);
        Assert.Equal(1f, f.Clutch);
        Assert.Equal(180f, f.SpeedKmh, 3);
        Assert.Equal(4, f.Gear);
        Assert.Equal(AidActivity.Active, f.Abs);
    }

    [Fact]
    public void Reads_iracing_variables_by_name()
    {
        // Header, var headers at 112, three rows; row 1 has the highest tick.
        const int varHeaders = IRacingSource.HeaderSize, bufLen = 64;
        (string Name, int Type, int Offset)[] vars =
        [
            ("ThrottleRaw", 4, 0), ("BrakeRaw", 4, 4), ("ClutchRaw", 4, 8), ("SteeringWheelAngle", 4, 12),
            ("SteeringWheelAngleMax", 4, 16), ("Gear", 2, 20), ("Speed", 4, 24), ("BrakeABSactive", 1, 28),
            ("SteeringWheelPctTorqueSign", 4, 32), ("IsOnTrack", 1, 36),
        ];
        int rows = varHeaders + vars.Length * IRacingSource.VarHeaderSize;
        using var mmf = Create(IRacingSource.MapName, rows + 3 * bufLen);
        if (mmf is null) return;
        using var a = mmf.CreateViewAccessor();
        a.Write(0, 2);              // ver
        a.Write(4, 1);              // status: connected
        a.Write(24, vars.Length);   // numVars
        a.Write(28, varHeaders);    // varHeaderOffset
        a.Write(32, 3);             // numBuf
        a.Write(36, bufLen);
        for (int i = 0; i < 3; i++)
        {
            a.Write(48 + i * 16, i == 1 ? 500 : 400);          // tickCount
            a.Write(48 + i * 16 + 4, rows + i * bufLen);       // bufOffset
        }
        for (int i = 0; i < vars.Length; i++)
        {
            int h = varHeaders + i * IRacingSource.VarHeaderSize;
            a.Write(h, vars[i].Type);
            a.Write(h + 4, vars[i].Offset);
            a.Write(h + 8, 1);
            var name = System.Text.Encoding.ASCII.GetBytes(vars[i].Name);
            a.WriteArray(h + 16, name, 0, name.Length);
        }
        int row = rows + bufLen;
        a.Write(row + 0, 0.75f);
        a.Write(row + 4, 0.5f);
        a.Write(row + 8, 0.9f);                  // clutch 0.9 engaged = pedal 10 % down
        a.Write(row + 12, MathF.PI / 2);         // 90° to the left
        a.Write(row + 16, MathF.PI * 2);         // 360° lock to lock
        a.Write(row + 20, 3);
        a.Write(row + 24, 20f);
        a.Write(row + 28, (byte)1);
        a.Write(row + 32, 1f);
        a.Write(row + 36, (byte)1);

        using var src = new IRacingSource();
        var f = new InputFrame();
        Assert.True(src.TryRead(ref f), $"{src.Status}: {src.StatusDetail}");
        Assert.Equal(0.75f, f.Throttle);
        Assert.Equal(0.5f, f.Brake);
        Assert.Equal(0.1f, f.Clutch, 4);
        Assert.Equal(-0.5f, f.Steering, 4);
        Assert.Equal(360f, f.SteeringRangeDeg, 2);
        Assert.Equal(3, f.Gear);
        Assert.Equal(72f, f.SpeedKmh, 3);
        Assert.Equal(AidActivity.Active, f.Abs);
        Assert.True(f.HasFfb);
        Assert.True(f.FfbClipping);

        // Same tick again: nothing new to push, still live.
        Assert.False(src.TryRead(ref f));
        Assert.Equal(SourceStatus.Live, src.Status);

        // Out of the car.
        a.Write(row + 36, (byte)0);
        a.Write(48 + 16, 501);
        Assert.False(src.TryRead(ref f));
        Assert.Equal(SourceStatus.Idle, src.Status);
    }

    [Fact]
    public void Layout_constants_match_known_sdk_sizes()
    {
        // rFactor 2 / LMU TelemInfoV01 is 1888 bytes; AMS2 v14 and R3E 3.x sizes from their headers.
        Assert.Equal(1888, LmuLayout.TelemInfoSize);
        Assert.Equal(14, Ams2Layout.ExpectedVersion);
        Assert.Equal(676, AcPhysicsLayout.absInAction);
    }
}

public class FfbTests
{
    [Fact]
    public void Normalized_output_clips_at_full_scale()
    {
        var t = new FfbTracker();
        var f = new InputFrame();
        t.Apply(0.5f, ref f);
        Assert.True(f.HasFfb);
        Assert.False(f.FfbClipping);
        t.Apply(-1f, ref f);
        Assert.True(f.FfbClipping);
        t.Apply(1.4f, ref f); // pre-clamp value while clipping
        Assert.True(f.FfbClipping);
        Assert.Equal(1f, f.Ffb);
        Assert.False(t.Unnormalized);
    }

    [Fact]
    public void Torque_units_switch_to_auto_scale_without_clip_marks()
    {
        var t = new FfbTracker();
        var f = new InputFrame();
        t.Apply(12f, ref f); // Nm, not a fraction
        Assert.True(t.Unnormalized);
        Assert.Equal(1f, f.Ffb);
        Assert.False(f.FfbClipping);
        t.Apply(6f, ref f);
        Assert.InRange(f.Ffb, 0.49f, 0.51f);
        Assert.False(f.FfbClipping);
    }

    [Fact]
    public void Ignores_nan()
    {
        var t = new FfbTracker();
        var f = new InputFrame { HasFfb = true };
        t.Apply(float.NaN, ref f);
        Assert.False(f.HasFfb);
    }
}

public class PmrPacketTests
{
    private sealed class Writer
    {
        private readonly List<byte> _b = [];
        public Writer U8(int v) { _b.Add((byte)v); return this; }
        public Writer U16(int v) { _b.AddRange(BitConverter.GetBytes((ushort)v)); return this; }
        public Writer I32(int v) { _b.AddRange(BitConverter.GetBytes(v)); return this; }
        public Writer F32(float v) { _b.AddRange(BitConverter.GetBytes(v)); return this; }
        public Writer Zeros(int n) { _b.AddRange(new byte[n]); return this; }
        public byte[] Bytes => [.. _b];
    }

    private static byte[] Telemetry(int vehicle, float steering, float throttle, float brake, float clutch, int gear, float speed,
        bool abs, bool tc, int wheels = 4, int gears = 6, int suspension = 4)
    {
        var w = new Writer().U8(PmrPackets.TypeParticipantVehicleTelemetry).U16(PmrPackets.TelemetryVersion).I32(vehicle);
        w.U8(wheels).Zeros(wheels * PmrPackets.WheelSize);
        w.Zeros(12 + 16 + 6 * 12).F32(speed).Zeros(8);
        w.Zeros(28 * 4).Zeros(4).U8(tc ? 1 : 0).Zeros(2);
        w.U8(gears).Zeros(gears * 8);
        w.U8(suspension).Zeros(suspension * 4).Zeros(4);
        w.F32(steering).F32(throttle).F32(brake).F32(clutch).F32(0).I32(gear);
        w.Zeros(5 * 4 + 2);
        w.Zeros(12 + 7 * 4).U8(abs ? 1 : 0);
        w.Zeros(2 * 12 + 12 * 4 + 3 + 1); // constant data
        return w.Bytes;
    }

    [Fact]
    public void Parses_vehicle_telemetry_with_variable_length_parts()
    {
        var p = Telemetry(7, steering: -0.4f, throttle: 0.9f, brake: 0.2f, clutch: 0.1f, gear: 5, speed: 50f, abs: true, tc: false,
            wheels: 4, gears: 7, suspension: 2);
        Assert.True(PmrPackets.TryParseTelemetry(p, out var t));
        Assert.Equal(7, t.VehicleId);
        Assert.Equal(-0.4f, t.Steering);
        Assert.Equal(0.9f, t.Throttle);
        Assert.Equal(0.2f, t.Brake);
        Assert.Equal(0.1f, t.Clutch);
        Assert.Equal(5, t.Gear);
        Assert.Equal(50f, t.SpeedMs);
        Assert.True(t.AbsActive);
        Assert.False(t.TcActive);

        Assert.False(PmrPackets.TryParseTelemetry(p.AsSpan(0, 200), out _));
        p[1] = 9; // unknown version
        Assert.False(PmrPackets.TryParseTelemetry(p, out _));
    }

    [Fact]
    public void Follows_the_players_car()
    {
        using var src = new PmrUdpSource(port: 0);
        var f = new InputFrame();
        src.Accept(Telemetry(1, 0, 0.3f, 0, 0, 2, 10, false, false));
        Assert.True(src.TryRead(ref f));           // only one car so far: take it
        Assert.Equal(0.3f, f.Throttle);

        src.Accept(Telemetry(2, 0, 0.6f, 0, 0, 3, 10, false, false));
        Assert.False(src.TryRead(ref f));          // second car, player unknown: ignore

        var race = new Writer().U8(PmrPackets.TypeParticipantRaceState).U16(PmrPackets.RaceStateVersion).I32(2).U8(1).Bytes;
        src.Accept(race);
        src.Accept(Telemetry(2, 0, 0.6f, 0, 0, 3, 10, false, true));
        Assert.True(src.TryRead(ref f));
        Assert.Equal(0.6f, f.Throttle);
        Assert.Equal(AidActivity.Active, f.Tc);
    }
}
