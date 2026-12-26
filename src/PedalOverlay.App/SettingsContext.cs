using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Core.Settings;
using PedalOverlay.Telemetry;

namespace PedalOverlay.App;

/// <summary>
/// State shared by the settings window and its pages: the profile being edited and the live status
/// shown in the navigation pane. Refreshed from <see cref="AppHost.StatusChanged"/>.
/// </summary>
public sealed class SettingsContext : Observable
{
    private Profile _selected;
    private Profile _active;
    private string _gameStatus = "", _gameNote = "", _vrStatus = "", _desktopStatus = "", _previewBadge = "";
    private string _hotkeyFailures = "";
    private bool _gameLive, _vrOn, _desktopOn, _editMode, _previewLive;

    public SettingsContext(AppHost host)
    {
        Host = host;
        _selected = _active = host.Profiles.Active;
        Refresh();
    }

    public AppHost Host { get; }
    public AppSettings Settings => Host.Settings;
    public UpdateService Updates => Host.Updates;
    public ObservableCollection<Profile> Profiles => Host.Profiles.Profiles;

    /// <summary>The profile the Widget, Placement and Games pages edit.</summary>
    public Profile Selected
    {
        get => _selected;
        set
        {
            if (value is null) return; // the combo box clears its selection while its list refreshes
            if (Set(ref _selected, value)) OnPropertyChanged(nameof(SelectedIsActive));
        }
    }

    public Profile Active { get => _active; private set { if (Set(ref _active, value)) OnPropertyChanged(nameof(SelectedIsActive)); } }
    public bool SelectedIsActive => ReferenceEquals(_selected, _active);

    public bool EditMode { get => _editMode; private set { if (Set(ref _editMode, value)) OnPropertyChanged(nameof(EditButtonText)); } }
    public string EditButtonText => EditMode ? "Done editing" : "Edit placement";

    public string GameStatus { get => _gameStatus; private set => Set(ref _gameStatus, value); }
    public string GameNote { get => _gameNote; private set => Set(ref _gameNote, value); }
    public bool GameLive { get => _gameLive; private set => Set(ref _gameLive, value); }
    public string VrStatus { get => _vrStatus; private set => Set(ref _vrStatus, value); }
    public bool VrOn { get => _vrOn; private set => Set(ref _vrOn, value); }
    public string DesktopStatus { get => _desktopStatus; private set => Set(ref _desktopStatus, value); }
    public bool DesktopOn { get => _desktopOn; private set => Set(ref _desktopOn, value); }

    public string PreviewBadge { get => _previewBadge; private set => Set(ref _previewBadge, value); }
    public bool PreviewLive { get => _previewLive; private set => Set(ref _previewLive, value); }

    public string HotkeyFailures { get => _hotkeyFailures; private set { if (Set(ref _hotkeyFailures, value)) OnPropertyChanged(nameof(HasHotkeyFailures)); } }
    public bool HasHotkeyFailures => _hotkeyFailures.Length > 0;

    public event Action? ProfilesChanged;

    /// <summary>Call after games are assigned or profiles renamed so lists showing them update.</summary>
    public void NotifyProfilesChanged() => ProfilesChanged?.Invoke();

    public void Refresh()
    {
        var s = Host.Hub.Status;
        Active = Host.Profiles.Active;
        EditMode = Host.State.EditMode;

        var game = Host.Detector.Current;
        bool running = game != GameId.None;
        GameLive = running && s.Status == SourceStatus.Live;
        GameStatus = running ? $"{Games.NameOf(game)} · {Describe(s.Status)}" : "No game running";
        GameNote = s.UsingFallback && running ? "wheel & pedals" : "";

        VrOn = Host.State.VrConnected && Host.Profiles.Active.Vr.Enabled;
        VrStatus = Host.State.VrConnected
            ? (Host.Profiles.Active.Vr.Enabled ? "SteamVR overlay shown" : "SteamVR · overlay off")
            : "SteamVR not running";
        DesktopOn = Host.DesktopWindow.IsVisible;
        DesktopStatus = DesktopOn ? "Desktop window shown" : "Desktop window hidden";

        PreviewLive = running;
        PreviewBadge = running ? "LIVE · " + Games.NameOf(game) : "DEMO LAP";

        var failures = Host.Hotkeys.Failures;
        HotkeyFailures = failures.Count > 0 ? string.Join(", ", failures.Distinct()) : "";
    }

    private static string Describe(SourceStatus s) => s switch
    {
        SourceStatus.Live => "live",
        SourceStatus.Idle => "not driving",
        SourceStatus.Waiting => "waiting for data",
        SourceStatus.Incompatible => "format mismatch",
        _ => s.ToString().ToLowerInvariant(),
    };
}

/// <summary>Converts between a numeric property and a double, optionally scaled (meters ↔ cm, 0–1 ↔ %).</summary>
public sealed class NumberConverter : IValueConverter
{
    public double Scale { get; set; } = 1;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is null ? null : (object)(System.Convert.ToDouble(value, CultureInfo.InvariantCulture) * Scale);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is null) return Binding.DoNothing;
        double d = System.Convert.ToDouble(value, CultureInfo.InvariantCulture) / Scale;
        var type = Nullable.GetUnderlyingType(targetType) ?? targetType;
        return System.Convert.ChangeType(d, type, CultureInfo.InvariantCulture);
    }
}

/// <summary>Visible when the value's text equals the parameter (e.g. an enum member name).</summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>"On" / "Off" label next to a toggle switch, as in Windows Settings.</summary>
public sealed class OnOffConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? "On" : "Off";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Collapsed when true, visible when false.</summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the value is a non-empty string.</summary>
public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    /// <summary>Visible for a non-null, non-empty value; the parameter "Invert" flips it.</summary>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool present = value is string s ? s.Length > 0 : value is not null;
        if (parameter as string == "Invert") present = !present;
        return present ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NotConverter : IValueConverter
{
    public static readonly NotConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>True when the value's text equals the converter parameter (e.g. an enum member name).</summary>
public sealed class EqualsConverter : IValueConverter
{
    public static readonly EqualsConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
