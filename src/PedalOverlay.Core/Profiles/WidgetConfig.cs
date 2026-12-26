using System.Text.Json;
using System.Text.Json.Serialization;

namespace PedalOverlay.Core.Profiles;

public enum WheelIcon
{
    Formula,
    Round,
    Custom,
}

public enum SpeedUnit
{
    Kmh,
    Mph,
}

public sealed class WidgetConfig : Observable
{
    public TracesConfig Traces { get; set; } = new();
    public BarsConfig Bars { get; set; } = new();
    public WheelConfig Wheel { get; set; } = new();
    public InfoConfig Info { get; set; } = new();
    /// <summary>Fixed palette; not saved in profiles (colors aren't user-configurable).</summary>
    [JsonIgnore]
    public ColorsConfig Colors { get; set; } = new();

    private float _backgroundOpacity = 0.72f;
    public float BackgroundOpacity { get => _backgroundOpacity; set => Set(ref _backgroundOpacity, Math.Clamp(value, 0f, 1f)); }
}

public sealed class TracesConfig : Observable
{
    private bool _show = true, _throttle = true, _brake = true, _clutch, _steering, _ffb = true, _absMarkers = true;
    private float _seconds = 5f, _lineWidth = 2.5f, _width = 480f;

    public bool Show { get => _show; set => Set(ref _show, value); }
    /// <summary>How many seconds of history the graph shows.</summary>
    public float Seconds { get => _seconds; set => Set(ref _seconds, Math.Clamp(value, 1f, 30f)); }
    public bool Throttle { get => _throttle; set => Set(ref _throttle, value); }
    public bool Brake { get => _brake; set => Set(ref _brake, value); }
    public bool Clutch { get => _clutch; set => Set(ref _clutch, value); }
    public bool Steering { get => _steering; set => Set(ref _steering, value); }
    /// <summary>Force-feedback output, in games that report it (AC, ACC, AC EVO, LMU, RaceRoom).</summary>
    public bool Ffb { get => _ffb; set => Set(ref _ffb, value); }
    /// <summary>Mark samples where ABS was active on the brake trace.</summary>
    public bool AbsMarkers { get => _absMarkers; set => Set(ref _absMarkers, value); }
    public float LineWidth { get => _lineWidth; set => Set(ref _lineWidth, Math.Clamp(value, 0.5f, 8f)); }
    /// <summary>Graph width in widget pixels (before scaling).</summary>
    public float Width { get => _width; set => Set(ref _width, Math.Clamp(value, 120f, 1600f)); }
}

public sealed class BarsConfig : Observable
{
    private bool _show = true, _throttle = true, _brake = true, _clutch = true, _ffb = true, _percent = true;

    public bool Show { get => _show; set => Set(ref _show, value); }
    public bool Throttle { get => _throttle; set => Set(ref _throttle, value); }
    public bool Brake { get => _brake; set => Set(ref _brake, value); }
    public bool Clutch { get => _clutch; set => Set(ref _clutch, value); }
    /// <summary>FFB output level; turns the clip color while the wheel clips.</summary>
    public bool Ffb { get => _ffb; set => Set(ref _ffb, value); }
    public bool Percent { get => _percent; set => Set(ref _percent, value); }
}

public sealed class WheelConfig : Observable
{
    private bool _show = true, _useGameRotation = true;
    private WheelIcon _icon = WheelIcon.Round;
    private string? _customImage;
    private float _rotationDeg = 900f;

    public bool Show { get => _show; set => Set(ref _show, value); }
    // On the property: converters in the serializer options would win over one on the enum type.
    [JsonConverter(typeof(WheelIconJsonConverter))]
    public WheelIcon Icon { get => _icon; set => Set(ref _icon, value); }
    /// <summary>PNG/JPG/SVG drawn when <see cref="Icon"/> is Custom. Should face straight up, centered on the steering axis.</summary>
    public string? CustomImage { get => _customImage; set => Set(ref _customImage, value); }
    /// <summary>
    /// Lock-to-lock degrees of the wheelbase (as set in its driver, e.g. SimPro Manager). Used with the
    /// physical wheel position, or with the game's steering value when that isn't available.
    /// </summary>
    public float RotationDeg { get => _rotationDeg; set => Set(ref _rotationDeg, Math.Clamp(value, 90f, 2520f)); }
    public bool UseGameRotation { get => _useGameRotation; set => Set(ref _useGameRotation, value); }
}

public sealed class InfoConfig : Observable
{
    private bool _gear = true, _speed = true, _aidLights = true;
    private SpeedUnit _units = SpeedUnit.Kmh;

    public bool Gear { get => _gear; set => Set(ref _gear, value); }
    public bool Speed { get => _speed; set => Set(ref _speed, value); }
    public SpeedUnit Units { get => _units; set => Set(ref _units, value); }
    /// <summary>ABS / TC lights.</summary>
    public bool AidLights { get => _aidLights; set => Set(ref _aidLights, value); }

    public bool Any => Gear || Speed || AidLights;
}

public sealed class ColorsConfig : Observable
{
    private string _throttle = "#2FB344", _brake = "#E03131", _clutch = "#3B82F6", _steering = "#F2B705",
        _abs = "#FFD43B", _text = "#E7E9EE", _wheel = "#D5D9E0", _background = "#0B0D11",
        _ffb = "#8D939E", _ffbClip = "#FF3B3B";

    public string Throttle { get => _throttle; set => Set(ref _throttle, value); }
    public string Brake { get => _brake; set => Set(ref _brake, value); }
    public string Clutch { get => _clutch; set => Set(ref _clutch, value); }
    public string Steering { get => _steering; set => Set(ref _steering, value); }
    public string Abs { get => _abs; set => Set(ref _abs, value); }
    public string Ffb { get => _ffb; set => Set(ref _ffb, value); }
    public string FfbClip { get => _ffbClip; set => Set(ref _ffbClip, value); }
    public string Text { get => _text; set => Set(ref _text, value); }
    public string Wheel { get => _wheel; set => Set(ref _wheel, value); }
    public string Background { get => _background; set => Set(ref _background, value); }
}

/// <summary>
/// Reads wheel icons leniently: names that no longer exist (the Simagic photos of early builds) become
/// <see cref="WheelIcon.Round"/> instead of failing the whole profile.
/// </summary>
public sealed class WheelIconJsonConverter : JsonConverter<WheelIcon>
{
    public override WheelIcon Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String
            && Enum.TryParse<WheelIcon>(reader.GetString(), ignoreCase: true, out var icon)
            && Enum.IsDefined(icon))
            return icon;
        if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            reader.Skip();
        return WheelIcon.Round;
    }

    public override void Write(Utf8JsonWriter writer, WheelIcon value, JsonSerializerOptions options) =>
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
}
