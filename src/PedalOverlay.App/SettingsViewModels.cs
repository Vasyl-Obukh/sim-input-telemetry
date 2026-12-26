using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.App;

public sealed record Choice<T>(T Value, string Label);

/// <summary>One game row on the Games &amp; profile page.</summary>
public sealed class GameAssignment : Observable
{
    private readonly ProfileManager _profiles;
    private readonly Profile _profile;
    private readonly Action _changed;
    private bool _isRunning;
    private ImageSource? _icon;

    public GameAssignment(ProfileManager profiles, Profile profile, GameInfo info, Action changed)
    {
        _profiles = profiles;
        _profile = profile;
        _changed = changed;
        Info = info;
        var art = GameArt.GetAsync(info);
        if (art.IsCompletedSuccessfully) _icon = art.Result;
        else
        {
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            art.ContinueWith(t => dispatcher.BeginInvoke(() => Icon = t.Result), TaskContinuationOptions.OnlyOnRanToCompletion);
        }
    }

    public GameInfo Info { get; }

    public bool IsAssigned
    {
        get => _profile.Games.Contains(Info.Id);
        set
        {
            _profiles.AssignGame(_profile, Info.Id, value);
            OnPropertyChanged(nameof(IsAssigned));
            OnPropertyChanged(nameof(OwnerText));
            _changed();
        }
    }

    public bool IsRunning { get => _isRunning; set => Set(ref _isRunning, value); }

    /// <summary>"In “Endurance”" when another profile uses this game, otherwise empty.</summary>
    public string OwnerText
    {
        get
        {
            var owner = _profiles.Profiles.FirstOrDefault(p => !ReferenceEquals(p, _profile) && p.Games.Contains(Info.Id));
            return owner is null ? "" : $"In “{owner.Name}”";
        }
    }

    public string Abbreviation => Info.Id switch
    {
        GameId.AssettoCorsa => "AC",
        GameId.AssettoCorsaCompetizione => "ACC",
        GameId.AssettoCorsaEvo => "EVO",
        GameId.LeMansUltimate => "LMU",
        GameId.Automobilista2 => "AMS2",
        GameId.RaceRoom => "R3E",
        GameId.F1_23 => "F1 23",
        GameId.F1_24 => "F1 24",
        GameId.F1_25 => "F1 25",
        GameId.IRacing => "iR",
        GameId.ProjectCars => "PC1",
        GameId.ProjectCars2 => "PC2",
        GameId.ProjectCars3 => "PC3",
        GameId.ProjectMotorRacing => "PMR",
        _ => "",
    };

    /// <summary>The game's own icon once found (see <see cref="GameArt"/>); null shows the abbreviation.</summary>
    public ImageSource? Icon { get => _icon; private set => Set(ref _icon, value); }

    /// <summary>What this game's telemetry adds to the widget.</summary>
    public string Capabilities => Info.Id switch
    {
        GameId.AssettoCorsa or GameId.AssettoCorsaCompetizione or GameId.AssettoCorsaEvo => "Force feedback trace",
        GameId.LeMansUltimate or GameId.RaceRoom or GameId.IRacing => "Force feedback trace · Wheel rotation from the game",
        GameId.Automobilista2 or GameId.ProjectCars or GameId.ProjectCars2 or GameId.ProjectCars3 => "No force feedback data",
        GameId.ProjectMotorRacing => "ABS and TC lights · No force feedback data",
        GameId.F1_23 or GameId.F1_24 or GameId.F1_25 => "No force feedback data",
        _ => "",
    };

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsAssigned));
        OnPropertyChanged(nameof(OwnerText));
    }
}

public enum AxisRole { Throttle, Brake, Clutch, Steering }

/// <summary>One axis row on the Devices page.</summary>
public sealed class AxisRow : Observable
{
    private readonly AppSettings _settings;
    private readonly Action _save;
    private double _level;
    private bool _isDetecting;
    private string _status = "";

    public AxisRow(AppSettings settings, AxisRole role, Action save)
    {
        _settings = settings;
        Role = role;
        _save = save;
    }

    public AxisRole Role { get; }
    public string Label => Role.ToString();

    public DeviceAxisBinding? Binding
    {
        get => Role switch
        {
            AxisRole.Throttle => _settings.ThrottleAxis,
            AxisRole.Brake => _settings.BrakeAxis,
            AxisRole.Clutch => _settings.ClutchAxis,
            _ => _settings.SteeringAxis,
        };
        set
        {
            switch (Role)
            {
                case AxisRole.Throttle: _settings.ThrottleAxis = value; break;
                case AxisRole.Brake: _settings.BrakeAxis = value; break;
                case AxisRole.Clutch: _settings.ClutchAxis = value; break;
                default: _settings.SteeringAxis = value; break;
            }
            _save();
            Refresh();
        }
    }

    public bool IsMapped => Binding is not null;

    public string Description => Status.Length > 0 ? Status
        : Binding is { } b ? $"{b.DeviceName} · {b.Axis} axis"
        : Role == AxisRole.Steering ? "Not set · uses your force feedback base" : "Not set";

    public bool Invert
    {
        get => Binding?.Invert ?? false;
        set
        {
            if (Binding is null) return;
            Binding.Invert = value;
            _save();
            OnPropertyChanged(nameof(Invert));
        }
    }

    /// <summary>Live position, 0–1.</summary>
    public double Level { get => _level; set => Set(ref _level, value); }

    public bool IsDetecting
    {
        get => _isDetecting;
        set { if (Set(ref _isDetecting, value)) OnPropertyChanged(nameof(IsIdle)); }
    }

    public bool IsIdle => !_isDetecting;

    /// <summary>Detection prompt or result, shown in place of the device name.</summary>
    public string Status
    {
        get => _status;
        set { if (Set(ref _status, value)) OnPropertyChanged(nameof(Description)); }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(IsMapped));
        OnPropertyChanged(nameof(Invert));
    }
}

/// <summary>A game in the "Invert clutch" list.</summary>
public sealed class InvertClutchItem(AppSettings settings, GameId game, Action changed) : Observable
{
    public string Name => Games.NameOf(game);

    public bool IsChecked
    {
        get => settings.InvertClutchGames.Contains(game);
        set
        {
            settings.InvertClutchGames.Remove(game);
            if (value) settings.InvertClutchGames.Add(game);
            OnPropertyChanged(nameof(IsChecked));
            changed();
        }
    }
}

/// <summary>One hotkey row on the Hotkeys page.</summary>
public sealed record HotkeyField(string Property, string Label, bool ModifierOnly = false);

/// <summary>"Default · ACC, LMU" under each profile name.</summary>
public sealed class ProfileSubtitleConverter : IValueConverter
{
    public static readonly ProfileSubtitleConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not Profile p) return "";
        var games = string.Join(", ", p.Games.Select(Abbreviate));
        if (p.IsDefault) return games.Length > 0 ? "Default · " + games : "Default · other games";
        return games.Length > 0 ? games : "No game assigned";
    }

    private static string Abbreviate(GameId id) => id switch
    {
        GameId.AssettoCorsa => "AC",
        GameId.AssettoCorsaCompetizione => "ACC",
        GameId.AssettoCorsaEvo => "AC EVO",
        GameId.LeMansUltimate => "LMU",
        GameId.Automobilista2 => "AMS2",
        GameId.RaceRoom => "RaceRoom",
        GameId.ProjectCars => "PCARS",
        GameId.ProjectCars2 => "PCARS 2",
        GameId.ProjectCars3 => "PCARS 3",
        GameId.ProjectMotorRacing => "PMR",
        _ => Games.NameOf(id),
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
