using System.Net;
using System.Net.Sockets;
using PedalOverlay.Core;

namespace PedalOverlay.Telemetry.Sources;

/// <summary>F1 23 / 24 / 25 UDP telemetry. A background thread receives packets; TryRead returns the latest values.</summary>
public sealed class F1UdpSource : ITelemetrySource
{
    private readonly int _port;
    private readonly object _lock = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private UdpClient? _udp;

    private F1Packets.CarTelemetry _telemetry;
    private double _lastTelemetryTime = double.NegativeInfinity;
    private bool _newData;
    private string? _bindError;

    public F1UdpSource(GameId game, int port)
    {
        Game = game;
        _port = port;
        Name = $"{Games.NameOf(game)} UDP :{port}";
        _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "F1 UDP" };
        _thread.Start();
    }

    public GameId Game { get; }
    public string Name { get; }
    public SourceStatus Status { get; private set; } = SourceStatus.Waiting;
    public string? StatusDetail { get; private set; }

    public bool TryRead(ref InputFrame f)
    {
        lock (_lock)
        {
            double age = Clock.Now - _lastTelemetryTime;
            if (_bindError is not null)
            {
                Status = SourceStatus.Waiting;
                StatusDetail = _bindError;
                return false;
            }
            if (age > 1.0)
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
            f.Steering = InputFrame.ClampSigned(t.Steer);
            f.SteeringRangeDeg = 0;
            f.Gear = t.Gear;
            f.HasGear = t.Gear >= -1;
            f.SpeedKmh = t.SpeedKmh;
            f.HasSpeed = true;
            // F1 cars have no ABS or traction control.
            f.Abs = AidActivity.Unsupported;
            f.Tc = AidActivity.Unsupported;

            Status = SourceStatus.Live;
            StatusDetail = null;
            return true;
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
            lock (_lock) _bindError = $"Can't listen on UDP port {_port} ({ex.SocketErrorCode}). Another app may be using it; change the port in the game and in Settings.";
            return;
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

            if (!F1Packets.TryParseHeader(data, out var header)) continue;
            if (F1Packets.TryParseCarTelemetry(data, header, out var tel))
            {
                lock (_lock)
                {
                    _telemetry = tel;
                    _lastTelemetryTime = Clock.Now;
                    _newData = true;
                }
            }
        }
    }

    public void Dispose()
    {
        _stop = true;
        _udp?.Dispose();
        _thread.Join(1000);
    }
}
