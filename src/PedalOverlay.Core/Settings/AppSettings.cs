namespace PedalOverlay.Core.Settings;

/// <summary>App-wide settings (not per profile).</summary>
public sealed class AppSettings : Observable
{
    private int _f1UdpPort = 20777;
    private bool _directInputFallback = true;
    private bool _startWithSteamVr;
    private bool _desktopOverlayInVr;
    private bool _wheelFromDevice = true;
    private bool _autoUpdate = true;

    public HotkeySettings Hotkeys { get; set; } = new();

    /// <summary>UDP port the F1 games send telemetry to.</summary>
    public int F1UdpPort { get => _f1UdpPort; set => Set(ref _f1UdpPort, Math.Clamp(value, 1, 65535)); }

    /// <summary>Read wheel/pedals directly when no game telemetry is available.</summary>
    public bool DirectInputFallback { get => _directInputFallback; set => Set(ref _directInputFallback, value); }

    /// <summary>Register with SteamVR so the app starts together with SteamVR.</summary>
    public bool StartWithSteamVr { get => _startWithSteamVr; set => Set(ref _startWithSteamVr, value); }

    /// <summary>Keep the desktop window visible while a VR overlay is active.</summary>
    public bool DesktopOverlayInVr { get => _desktopOverlayInVr; set => Set(ref _desktopOverlayInVr, value); }

    /// <summary>
    /// Turn the wheel icon with the physical wheel, read from the wheelbase (the mapped steering axis, or the
    /// first force-feedback device found). Games like AC report steering relative to the car's lock instead.
    /// </summary>
    public bool WheelFromDevice { get => _wheelFromDevice; set => Set(ref _wheelFromDevice, value); }

    /// <summary>Check for new versions every few hours and download them in the background.</summary>
    public bool AutoUpdate { get => _autoUpdate; set => Set(ref _autoUpdate, value); }

    /// <summary>Games whose clutch telemetry is reported as engagement (1 = pedal released) and must be inverted.</summary>
    public List<GameId> InvertClutchGames { get; set; } = [GameId.AssettoCorsa];

    public DeviceAxisBinding? ThrottleAxis { get; set; }
    public DeviceAxisBinding? BrakeAxis { get; set; }
    public DeviceAxisBinding? ClutchAxis { get; set; }
    public DeviceAxisBinding? SteeringAxis { get; set; }
}

public sealed class HotkeySettings : Observable
{
    public string ToggleEdit { get; set; } = "Ctrl+Alt+E";
    public string ToggleVisible { get; set; } = "Ctrl+Alt+H";
    public string NextProfile { get; set; } = "Ctrl+Alt+P";

    public string MoveUp { get; set; } = "NumPad8";
    public string MoveDown { get; set; } = "NumPad2";
    public string MoveLeft { get; set; } = "NumPad4";
    public string MoveRight { get; set; } = "NumPad6";
    public string MoveFarther { get; set; } = "NumPad9";
    public string MoveCloser { get; set; } = "NumPad3";
    public string PitchUp { get; set; } = "NumPad7";
    public string PitchDown { get; set; } = "NumPad1";
    public string YawLeft { get; set; } = "Divide";
    public string YawRight { get; set; } = "Multiply";
    public string Larger { get; set; } = "Add";
    public string Smaller { get; set; } = "Subtract";
    public string Reset { get; set; } = "NumPad5";

    /// <summary>Hold with an edit key for fine steps. Ctrl is used because Shift changes what numpad keys send.</summary>
    public string FineModifier { get; set; } = "Ctrl";

    public IEnumerable<(EditAction Action, string Keys)> EditBindings()
    {
        yield return (EditAction.MoveUp, MoveUp);
        yield return (EditAction.MoveDown, MoveDown);
        yield return (EditAction.MoveLeft, MoveLeft);
        yield return (EditAction.MoveRight, MoveRight);
        yield return (EditAction.MoveFarther, MoveFarther);
        yield return (EditAction.MoveCloser, MoveCloser);
        yield return (EditAction.PitchUp, PitchUp);
        yield return (EditAction.PitchDown, PitchDown);
        yield return (EditAction.YawLeft, YawLeft);
        yield return (EditAction.YawRight, YawRight);
        yield return (EditAction.Larger, Larger);
        yield return (EditAction.Smaller, Smaller);
        yield return (EditAction.Reset, Reset);
    }
}

public enum JoystickAxis
{
    X, Y, Z, RotationX, RotationY, RotationZ, Slider0, Slider1,
}

/// <summary>Maps one DirectInput axis to a pedal or the wheel.</summary>
public sealed class DeviceAxisBinding
{
    public Guid InstanceGuid { get; set; }
    public string DeviceName { get; set; } = "";
    public JoystickAxis Axis { get; set; }
    public int RawMin { get; set; }
    public int RawMax { get; set; } = 65535;
    public bool Invert { get; set; }
    public float Deadzone { get; set; } = 0.01f;

    /// <summary>Raw axis value to 0..1 with calibration, inversion and deadzone.</summary>
    public float Normalize(int raw)
    {
        float span = RawMax - RawMin;
        if (Math.Abs(span) < 1f) return 0f;
        float v = Math.Clamp((raw - RawMin) / span, 0f, 1f);
        if (Invert) v = 1f - v;
        if (v < Deadzone) v = 0f;
        else if (v > 1f - Deadzone) v = 1f;
        return v;
    }
}
