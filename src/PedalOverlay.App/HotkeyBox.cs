using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace PedalOverlay.App;

/// <summary>
/// Hotkey field: shows the current keys as key caps. Click it (or press Space/Enter on it), then press the key
/// or combination to use; Esc cancels. Fields marked <see cref="ModifierOnly"/> take a single modifier
/// (Ctrl, Alt or Shift).
/// </summary>
public sealed class HotkeyBox : Button
{
    private readonly KeyCaps _caps = new();
    private readonly TextBlock _prompt = new() { FontSize = 12, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _content = new() { Orientation = Orientation.Horizontal };
    private bool _capturing;
    private string _value = "";

    public HotkeyBox()
    {
        // Subclasses don't pick up the theme's implicit Button style on their own.
        SetResourceReference(StyleProperty, typeof(Button));
        _prompt.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextFillColorPrimaryBrush");
        _content.Children.Add(_caps);
        _content.Children.Add(_prompt);
        Content = _content;
        HorizontalContentAlignment = HorizontalAlignment.Right;
        MinWidth = 110;
        ShowValue();
    }

    public bool ModifierOnly { get; init; }

    /// <summary>The action this key runs, for screen readers.</summary>
    public string Label { get; init; } = "Hotkey";

    /// <summary>Raised when capturing starts (hotkeys should be released so they reach this field).</summary>
    public event Action? CaptureStarted;
    /// <summary>Raised when capturing ends, with the new value or null when cancelled.</summary>
    public event Action<HotkeyBox, string?>? CaptureEnded;

    public string Value
    {
        get => _value;
        set
        {
            _value = value;
            if (!_capturing) ShowValue();
        }
    }

    private void ShowValue()
    {
        _caps.Keys = _value;
        _prompt.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(this, $"{Label}: {_value}");
    }

    protected override void OnClick()
    {
        base.OnClick();
        Focus();
        StartCapture();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        EndCapture(null);
    }

    private void StartCapture()
    {
        if (_capturing) return;
        _capturing = true;
        _caps.Keys = "";
        _prompt.Text = ModifierOnly ? "Press Ctrl, Alt or Shift…" : "Press keys…";
        _prompt.Visibility = Visibility.Visible;
        SetResourceReference(BorderBrushProperty, "SystemAccentColorPrimaryBrush");
        BorderThickness = new Thickness(2);
        CaptureStarted?.Invoke();
    }

    private void EndCapture(string? result)
    {
        if (!_capturing) return;
        _capturing = false;
        ClearValue(BorderBrushProperty);
        ClearValue(BorderThicknessProperty);
        if (result is not null) _value = result;
        ShowValue();
        CaptureEnded?.Invoke(this, result);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (!_capturing)
        {
            base.OnPreviewKeyDown(e);
            return;
        }
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
        if (key == Key.Tab) { EndCapture(null); return; } // let focus move on
        e.Handled = true;
        if (key == Key.Escape) { EndCapture(null); return; }

        string? modifier = key switch
        {
            Key.LeftCtrl or Key.RightCtrl => "Ctrl",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LWin or Key.RWin => "Win",
            _ => null,
        };

        if (ModifierOnly)
        {
            if (modifier is "Ctrl" or "Alt" or "Shift") EndCapture(modifier);
            return;
        }

        if (modifier is not null)
        {
            // Show the modifiers held so far until a real key arrives.
            _caps.Keys = Combine(Keyboard.Modifiers, null);
            return;
        }

        string combo = Combine(Keyboard.Modifiers, key);
        if (HotkeyManager.TryParse(combo, out _, out _)) EndCapture(combo);
    }

    // Space and Enter start capturing through Click; while capturing they are keys to record.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!_capturing) base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (!_capturing) base.OnKeyUp(e);
    }

    private static string Combine(ModifierKeys mods, Key? key)
    {
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (key is { } k) parts.Add(k.ToString());
        return string.Join("+", parts);
    }
}
