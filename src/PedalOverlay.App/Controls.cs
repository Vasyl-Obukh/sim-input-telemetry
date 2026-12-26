using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace PedalOverlay.App;

/// <summary>A settings page that wants the 4 Hz status tick (live values, key hints).</summary>
public interface ISettingsPage
{
    void Refresh();
}

/// <summary>
/// Title and description on the left, the setting's control on the right: the layout of a Windows 11
/// settings card. Used as a card header and for rows inside expanded cards.
/// </summary>
[ContentProperty(nameof(Trailing))]
public sealed class CardHeader : Grid
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(CardHeader), new PropertyMetadata("", (d, e) => ((CardHeader)d)._title.Text = (string)e.NewValue));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(CardHeader), new PropertyMetadata("", (d, e) => ((CardHeader)d).SetDescription((string?)e.NewValue)));

    private readonly TextBlock _title = new();
    private readonly TextBlock _description = new() { Visibility = Visibility.Collapsed };
    private UIElement? _trailing;

    public CardHeader()
    {
        _title.SetResourceReference(StyleProperty, "CardTitle");
        _description.SetResourceReference(StyleProperty, "Caption");
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(_title);
        text.Children.Add(_description);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Children.Add(text);
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    /// <summary>The control shown on the right (a switch, number box, button…).</summary>
    public UIElement? Trailing
    {
        get => _trailing;
        set
        {
            if (_trailing is not null) Children.Remove(_trailing);
            _trailing = value;
            if (value is null) return;
            if (value is FrameworkElement fe && fe.ReadLocalValue(VerticalAlignmentProperty) == DependencyProperty.UnsetValue)
                fe.VerticalAlignment = VerticalAlignment.Center;
            SetColumn(value, 1);
            Children.Add(value);
        }
    }

    private void SetDescription(string? text)
    {
        _description.Text = text ?? "";
        _description.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>Shows a hotkey such as "Ctrl+Alt+E" as key caps.</summary>
public sealed class KeyCaps : StackPanel
{
    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys), typeof(string), typeof(KeyCaps), new PropertyMetadata("", (d, _) => ((KeyCaps)d).Rebuild()));

    public KeyCaps()
    {
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
    }

    public string Keys { get => (string)GetValue(KeysProperty); set => SetValue(KeysProperty, value); }

    private void Rebuild()
    {
        Children.Clear();
        foreach (var part in KeyNames.Split(Keys))
            Children.Add(Cap(part));
    }

    public static Border Cap(string text)
    {
        var tb = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var b = new Border { Child = tb };
        b.SetResourceReference(StyleProperty, "KeyCap");
        return b;
    }
}

/// <summary>Display names for hotkey strings: "NumPad8" → "Num 8", "Divide" → "Num /".</summary>
public static class KeyNames
{
    public static IEnumerable<string> Split(string? hotkey) =>
        string.IsNullOrWhiteSpace(hotkey) ? [] : hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Display);

    public static string Display(string key) => key switch
    {
        _ when key.StartsWith("NumPad", StringComparison.OrdinalIgnoreCase) && key.Length == 7 => "Num " + key[6],
        "Divide" => "Num /",
        "Multiply" => "Num *",
        "Add" => "Num +",
        "Subtract" => "Num −",
        "Decimal" => "Num .",
        "Control" => "Ctrl",
        "Return" or "Enter" => "Enter",
        "Next" => "Page Down",
        "Prior" => "Page Up",
        "Back" => "Backspace",
        "Capital" => "Caps Lock",
        "OemPlus" => "=",
        "OemMinus" => "-",
        "OemComma" => ",",
        "OemPeriod" => ".",
        _ when key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1]) => key[1].ToString(),
        _ => key,
    };
}

/// <summary>A short colored line and a label: the key for a trace color.</summary>
public sealed class ColorKey : StackPanel
{
    private readonly System.Windows.Shapes.Rectangle _line = new() { Width = 14, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public ColorKey()
    {
        Orientation = Orientation.Horizontal;
        Children.Add(_line);
        Children.Add(_text);
    }

    public string Color
    {
        get => _line.Fill?.ToString() ?? "";
        set => _line.Fill = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(value)!;
    }

    public string Text { get => _text.Text; set => _text.Text = value; }
}
