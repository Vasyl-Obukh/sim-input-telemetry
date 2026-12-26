using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.App.Pages;

public partial class HotkeysPage : UserControl, IDisposable
{
    private static readonly HotkeyField[] GlobalFields =
    [
        new(nameof(HotkeySettings.ToggleEdit), "Edit placement on / off"),
        new(nameof(HotkeySettings.ToggleVisible), "Show / hide widget"),
        new(nameof(HotkeySettings.NextProfile), "Next profile"),
    ];

    private static readonly HotkeyField[] EditFields =
    [
        new(nameof(HotkeySettings.MoveUp), "Move up"),
        new(nameof(HotkeySettings.MoveDown), "Move down"),
        new(nameof(HotkeySettings.MoveLeft), "Move left"),
        new(nameof(HotkeySettings.MoveRight), "Move right"),
        new(nameof(HotkeySettings.MoveFarther), "Move farther"),
        new(nameof(HotkeySettings.MoveCloser), "Move closer"),
        new(nameof(HotkeySettings.PitchUp), "Tilt top away"),
        new(nameof(HotkeySettings.PitchDown), "Tilt top toward you"),
        new(nameof(HotkeySettings.YawLeft), "Turn left"),
        new(nameof(HotkeySettings.YawRight), "Turn right"),
        new(nameof(HotkeySettings.Larger), "Larger"),
        new(nameof(HotkeySettings.Smaller), "Smaller"),
        new(nameof(HotkeySettings.Reset), "Reset position"),
        new(nameof(HotkeySettings.FineModifier), "Small steps (hold)", ModifierOnly: true),
    ];

    private readonly SettingsContext _ctx;
    private readonly List<HotkeyBox> _boxes = [];
    private bool _capturing;

    public HotkeysPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();
        Build();
    }

    private HotkeySettings Keys => _ctx.Settings.Hotkeys;

    private void Build()
    {
        _boxes.Clear();
        GlobalRows.Children.Clear();
        EditRows.Children.Clear();
        for (int i = 0; i < GlobalFields.Length; i++)
            GlobalRows.Children.Add(Row(GlobalFields[i], top: i > 0, left: false));
        for (int i = 0; i < EditFields.Length; i++)
            EditRows.Children.Add(Row(EditFields[i], top: i >= 2, left: i % 2 == 1));
    }

    private Border Row(HotkeyField field, bool top, bool left)
    {
        var pi = typeof(HotkeySettings).GetProperty(field.Property)!;
        var box = new HotkeyBox
        {
            Label = field.Label,
            ModifierOnly = field.ModifierOnly,
            Value = (string?)pi.GetValue(Keys) ?? "",
            Tag = pi,
        };
        box.CaptureStarted += () =>
        {
            _capturing = true;
            _ctx.Host.SuspendHotkeys();
        };
        box.CaptureEnded += OnCaptured;
        _boxes.Add(box);

        var header = new CardHeader { Title = field.Label, Trailing = box };
        var border = new Border
        {
            Child = header,
            Padding = new Thickness(16, 10, 16, 10),
            BorderThickness = new Thickness(left ? 1 : 0, top ? 1 : 0, 0, 0),
        };
        border.SetResourceReference(Border.BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        return border;
    }

    private void OnCaptured(HotkeyBox box, string? value)
    {
        _capturing = false;
        if (value is not null && box.Tag is PropertyInfo pi)
        {
            string old = (string?)pi.GetValue(Keys) ?? "";
            // Taking a key another action uses swaps the two, so no key ends up doing two things.
            if (!box.ModifierOnly)
            {
                foreach (var other in _boxes)
                {
                    if (other == box || other.ModifierOnly || other.Tag is not PropertyInfo op) continue;
                    if (!string.Equals((string?)op.GetValue(Keys), value, StringComparison.OrdinalIgnoreCase)) continue;
                    op.SetValue(Keys, old);
                    other.Value = old;
                }
            }
            pi.SetValue(Keys, value);
            _ctx.Host.Store.SaveSettings(_ctx.Settings);
        }
        _ctx.Host.ReapplyHotkeys();
        _ctx.Refresh();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        var defaults = new HotkeySettings();
        foreach (var p in typeof(HotkeySettings).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.PropertyType == typeof(string) && p.CanWrite))
            p.SetValue(Keys, p.GetValue(defaults));
        Build();
        _ctx.Host.Store.SaveSettings(_ctx.Settings);
        _ctx.Host.ReapplyHotkeys();
        _ctx.Refresh();
    }

    public void Dispose()
    {
        if (_capturing) _ctx.Host.ReapplyHotkeys();
    }
}
