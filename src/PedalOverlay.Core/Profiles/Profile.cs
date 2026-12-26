using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace PedalOverlay.Core.Profiles;

/// <summary>Where the widget sits and how it looks. One profile per game (or a shared default).</summary>
public sealed class Profile : Observable
{
    private string _name = "Default";
    private bool _isDefault;

    public string Name { get => _name; set => Set(ref _name, value); }

    /// <summary>Used when no profile is assigned to the running game.</summary>
    public bool IsDefault { get => _isDefault; set => Set(ref _isDefault, value); }

    public ObservableCollection<GameId> Games { get; set; } = [];

    public VrPlacement Vr { get; set; } = new();
    public DesktopPlacement Desktop { get; set; } = new();
    public WidgetConfig Widget { get; set; } = new();

    [JsonIgnore]
    public string? FilePath { get; set; }

    public override string ToString() => Name;
}

/// <summary>Pose in the SteamVR seated tracking space (origin = your head when you last recentered).</summary>
public sealed class VrPlacement : Observable
{
    private bool _enabled = true;
    private float _x, _y = -0.30f, _z = -0.62f;
    private float _pitch = -25f, _yaw, _roll;
    private float _widthMeters = 0.30f;
    private float _opacity = 1f;

    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    /// <summary>Meters, + right.</summary>
    public float X { get => _x; set => Set(ref _x, value); }
    /// <summary>Meters, + up.</summary>
    public float Y { get => _y; set => Set(ref _y, value); }
    /// <summary>Meters, - forward (away from you).</summary>
    public float Z { get => _z; set => Set(ref _z, value); }
    /// <summary>Degrees. Negative tilts the top away so the widget faces up toward your eyes.</summary>
    public float Pitch { get => _pitch; set => Set(ref _pitch, value); }
    public float Yaw { get => _yaw; set => Set(ref _yaw, value); }
    public float Roll { get => _roll; set => Set(ref _roll, value); }
    public float WidthMeters { get => _widthMeters; set => Set(ref _widthMeters, Math.Clamp(value, 0.05f, 3f)); }
    public float Opacity { get => _opacity; set => Set(ref _opacity, Math.Clamp(value, 0.05f, 1f)); }

    public void CopyFrom(VrPlacement o)
    {
        X = o.X; Y = o.Y; Z = o.Z; Pitch = o.Pitch; Yaw = o.Yaw; Roll = o.Roll;
        WidthMeters = o.WidthMeters; Opacity = o.Opacity; Enabled = o.Enabled;
    }
}

/// <summary>Position of the desktop overlay window, in device-independent pixels.</summary>
public sealed class DesktopPlacement : Observable
{
    private bool _enabled = true;
    private double _x = 60, _y = 60;
    private float _scale = 1f;

    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    public double X { get => _x; set => Set(ref _x, value); }
    public double Y { get => _y; set => Set(ref _y, value); }
    public float Scale { get => _scale; set => Set(ref _scale, Math.Clamp(value, 0.25f, 4f)); }
}
