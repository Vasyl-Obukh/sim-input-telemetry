using System.Net;
using System.Net.Sockets;
using PedalOverlay.Core;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>
/// Project Motor Racing UDP telemetry. PMR sends to the multicast group 224.0.0.150 by default (so other tools
/// can listen too) or to a unicast address; binding the port with address reuse receives either.
/// The player's car is identified from the race-state packets.
/// </summary>
public sealed class PmrUdpSource : ITelemetrySource
{
    private static readonly IPAddress MulticastGroup = IPAddress.Parse("224.0.0.150");

    private readonly int _port;
    private readonly object _lock = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private UdpClient? _udp;

    private PmrPackets.Telemetry _telemetry;
    private double _lastTelemetryTime = double.NegativeInfinity;
    private bool _newData;
    private string? _bindError;
    private int? _playerId;
    private int? _firstVehicle;
    private bool _severalVehicles;

    public PmrUdpSource(int port = Games.PmrUdpPort)
    {
        _port = port;
        Name = $"PMR UDP :{port}";
        _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "PMR UDP" };
        _thread.Start();
    }

    public GameId Game => GameId.ProjectMotorRacing;
    public string Name { get; }
    public SourceStatus Status { get; private set; } = SourceStatus.Waiting;
    public string? StatusDetail { get; private set; }

    public bool TryRead(ref InputFrame f)
    {
        lock (_lock)
        {
            if (_bindError is not null)
            {
                Status = SourceStatus.Waiting;
                StatusDetail = _bindError;
                return false;
            }
            if (Clock.Now - _lastTelemetryTime > 1.0)
            {
                Status = SourceStatus.Waiting;
                StatusDetail = $"No packets on UDP port {_port}. " + Games.Get(Game)?.SetupHint;
                return false;
            }
            if (!_newData) return false;
            _newData = false;

            var t = _telemetry;
            f.Throttle = InputFrame.Clamp01(t.Throttle);
            f.Brake = InputFrame.Clamp01(t.Brake);
            f.Clutch = InputFrame.Clamp01(t.Clutch);
            f.Steering = InputFrame.ClampSigned(t.Steering);
            f.SteeringRangeDeg = 0;
            f.Gear = t.Gear;
            f.HasGear = t.Gear is >= -1 and < 20;
            f.SpeedKmh = t.SpeedMs * 3.6f;
            f.HasSpeed = float.IsFinite(t.SpeedMs);
            f.Abs = t.AbsActive ? AidActivity.Active : AidActivity.Inactive;
            f.Tc = t.TcActive ? AidActivity.Active : AidActivity.Inactive;

            Status = SourceStatus.Live;
            StatusDetail = null;
            return true;
        }
    }

    /// <summary>Accepts telemetry for the player's car, or for the only car seen while the player isn't known yet.</summary>
    internal void Accept(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return;
        if (data[0] == PmrPackets.TypeParticipantRaceState && PmrPackets.TryParseRaceState(data, out var state))
        {
            if (state.IsPlayer) lock (_lock) _playerId = state.VehicleId;
            return;
        }
        if (data[0] != PmrPackets.TypeParticipantVehicleTelemetry || !PmrPackets.TryParseTelemetry(data, out var tel)) return;

        lock (_lock)
        {
            _firstVehicle ??= tel.VehicleId;
            if (tel.VehicleId != _firstVehicle) _severalVehicles = true;
            bool mine = _playerId is { } player ? tel.VehicleId == player : !_severalVehicles;
            if (!mine) return;
            _telemetry = tel;
            _lastTelemetryTime = Clock.Now;
            _newData = true;
        }
    }

    private void ReceiveLoop()
    {
        try
        {
            _udp = new UdpClient();
            _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            _udp.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
            _udp.Client.ReceiveTimeout = 500;
        }
        catch (SocketException ex)
        {
            lock (_lock) _bindError = $"Can't listen on UDP port {_port} ({ex.SocketErrorCode}). Another app may be using it.";
            return;
        }
        try
        {
            _udp.JoinMulticastGroup(MulticastGroup);
        }
        catch (SocketException)
        {
            // Unicast (UDP Host 127.0.0.1) still works without the group.
        }

        var remote = new IPEndPoint(IPAddress.Any, 0);
        while (!_stop)
        {
            byte[] data;
            try
            {
                data = _udp.Receive(ref remote);
            }
            catch (SocketException)
            {
                continue; // timeout; check _stop
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            Accept(data);
        }
    }

    public void Dispose()
    {
        _stop = true;
        _udp?.Dispose();
        _thread.Join(1000);
    }
}
