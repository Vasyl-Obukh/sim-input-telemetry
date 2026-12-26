using PedalOverlay.Core;
using PedalOverlay.Core.Settings;
using Vortice.DirectInput;

namespace PedalOverlay.Telemetry.Sources;

public sealed record GameController(Guid InstanceGuid, string Name);

/// <summary>Raw snapshot of all axes of one device, used for axis detection in the settings UI.</summary>
public sealed record AxisSnapshot(Guid InstanceGuid, string DeviceName, IReadOnlyDictionary<JoystickAxis, int> Values);

/// <summary>
/// Reads wheel and pedals directly through DirectInput (non-exclusive, background), so it works with any game
/// and while the app isn't focused. Used when no game telemetry is available.
/// </summary>
public sealed class DirectInputSource : ITelemetrySource
{
    private readonly AppSettings _settings;
    private readonly IDirectInput8 _di;
    private readonly Dictionary<Guid, IDirectInputDevice8> _devices = new();
    private readonly HashSet<Guid> _failed = new();
    private double _nextRetry;
    private Guid? _autoWheelbase;
    private double _nextWheelbaseScan;

    public DirectInputSource(AppSettings settings)
    {
        _settings = settings;
        _di = DInput.DirectInput8Create();
    }

    public GameId Game => GameId.None;
    public string Name => "Wheel & pedals (DirectInput)";
    public SourceStatus Status { get; private set; } = SourceStatus.Waiting;
    public string? StatusDetail { get; private set; }

    public bool HasAnyBinding =>
        _settings.ThrottleAxis is not null || _settings.BrakeAxis is not null ||
        _settings.ClutchAxis is not null || _settings.SteeringAxis is not null;

    public bool TryRead(ref InputFrame f)
    {
        if (!HasAnyBinding)
        {
            Status = SourceStatus.Waiting;
            StatusDetail = "No axes mapped. Map your wheel and pedals in Settings > Devices.";
            return false;
        }

        if (Clock.Now > _nextRetry)
        {
            _failed.Clear();
            _nextRetry = Clock.Now + 3;
        }

        var states = new Dictionary<Guid, JoystickState?>();
        bool any = false;
        f.Throttle = Read(_settings.ThrottleAxis, states, ref any);
        f.Brake = Read(_settings.BrakeAxis, states, ref any);
        f.Clutch = Read(_settings.ClutchAxis, states, ref any);
        f.Steering = _settings.SteeringAxis is null ? 0f : Read(_settings.SteeringAxis, states, ref any) * 2f - 1f;
        f.SteeringRangeDeg = 0;
        f.WheelSteering = f.Steering;
        f.HasWheelSteering = _settings.SteeringAxis is not null;
        f.HasGear = false;
        f.HasSpeed = false;
        f.Abs = AidActivity.Unsupported;
        f.Tc = AidActivity.Unsupported;

        if (!any)
        {
            Status = SourceStatus.Waiting;
            StatusDetail = "Mapped devices are not connected.";
            return false;
        }
        Status = SourceStatus.Live;
        StatusDetail = null;
        return true;
    }

    private float Read(DeviceAxisBinding? binding, Dictionary<Guid, JoystickState?> cache, ref bool any)
    {
        if (binding is null) return 0f;
        if (!cache.TryGetValue(binding.InstanceGuid, out var state))
        {
            state = Poll(binding.InstanceGuid);
            cache[binding.InstanceGuid] = state;
        }
        if (state is null) return 0f;
        any = true;
        return binding.Normalize(AxisValue(state, binding.Axis));
    }

    private JoystickState? Poll(Guid instance)
    {
        if (_failed.Contains(instance)) return null;
        try
        {
            if (!_devices.TryGetValue(instance, out var dev))
            {
                dev = _di.CreateDevice(instance);
                dev.SetDataFormat<RawJoystickState>();
                // No SetCooperativeLevel call: the DirectInput default is non-exclusive + background,
                // which is exactly what we want and doesn't need a window handle.
                dev.Acquire();
                _devices[instance] = dev;
            }
            dev.Poll();
            return dev.GetCurrentJoystickState();
        }
        catch (Exception)
        {
            if (_devices.Remove(instance, out var broken)) broken.Dispose();
            _failed.Add(instance);
            return null;
        }
    }

    /// <summary>
    /// Physical wheel position, -1..1 across the wheelbase's rotation. Uses the mapped steering axis;
    /// without one, the X axis of the first force-feedback controller (wheelbases are the only FFB devices
    /// on a typical rig, and report steering on X across the full 0..65535 range).
    /// </summary>
    public bool TryReadWheel(out float steering)
    {
        steering = 0f;
        var binding = _settings.SteeringAxis;
        if (binding is not null)
        {
            if (Clock.Now > _nextRetry)
            {
                _failed.Clear();
                _nextRetry = Clock.Now + 3;
            }
            var bound = Poll(binding.InstanceGuid);
            if (bound is null) return false;
            steering = binding.Normalize(AxisValue(bound, binding.Axis)) * 2f - 1f;
            return true;
        }

        if (_autoWheelbase is null)
        {
            if (Clock.Now < _nextWheelbaseScan) return false;
            _nextWheelbaseScan = Clock.Now + 5;
            _failed.Clear();
            _autoWheelbase = FindWheelbase();
            if (_autoWheelbase is null) return false;
        }

        var state = Poll(_autoWheelbase.Value);
        if (state is null)
        {
            _autoWheelbase = null;
            return false;
        }
        steering = Math.Clamp((state.X - 32767.5f) / 32767.5f, -1f, 1f);
        return true;
    }

    private Guid? FindWheelbase()
    {
        try
        {
            var ffb = _di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly | DeviceEnumerationFlags.ForceFeedback);
            var pick = ffb.FirstOrDefault(d => d.Type == DeviceType.Driving) ?? ffb.FirstOrDefault();
            return pick?.InstanceGuid;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static int AxisValue(JoystickState s, JoystickAxis axis) => axis switch
    {
        JoystickAxis.X => s.X,
        JoystickAxis.Y => s.Y,
        JoystickAxis.Z => s.Z,
        JoystickAxis.RotationX => s.RotationX,
        JoystickAxis.RotationY => s.RotationY,
        JoystickAxis.RotationZ => s.RotationZ,
        JoystickAxis.Slider0 => s.Sliders.Length > 0 ? s.Sliders[0] : 0,
        JoystickAxis.Slider1 => s.Sliders.Length > 1 ? s.Sliders[1] : 0,
        _ => 0,
    };

    /// <summary>Lists attached game controllers (wheels, pedals, shifters, button boxes).</summary>
    public IReadOnlyList<GameController> ListControllers()
    {
        try
        {
            return _di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly)
                .Select(d => new GameController(d.InstanceGuid, d.InstanceName.Trim()))
                .ToList();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Reads every axis of every attached controller once (for "press the pedal" detection).</summary>
    public IReadOnlyList<AxisSnapshot> SnapshotAll()
    {
        var result = new List<AxisSnapshot>();
        foreach (var c in ListControllers())
        {
            var s = Poll(c.InstanceGuid);
            if (s is null) continue;
            var values = Enum.GetValues<JoystickAxis>().ToDictionary(a => a, a => AxisValue(s, a));
            result.Add(new AxisSnapshot(c.InstanceGuid, c.Name, values));
        }
        return result;
    }

    public void Dispose()
    {
        foreach (var d in _devices.Values)
        {
            try { d.Unacquire(); } catch (Exception) { }
            d.Dispose();
        }
        _devices.Clear();
        _di.Dispose();
    }
}
