using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PedalOverlay.App;

/// <summary>A status dot followed by a line of text, as in the settings window's pane footer.</summary>
public sealed class StatusLine : UserControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(StatusLine), new PropertyMetadata("", (d, _) => ((StatusLine)d).Update()));
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(
        nameof(Note), typeof(string), typeof(StatusLine), new PropertyMetadata("", (d, _) => ((StatusLine)d).Update()));
    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(StatusLine), new PropertyMetadata(false, (d, _) => ((StatusLine)d).Update()));
    public static readonly DependencyProperty IsWarningProperty = DependencyProperty.Register(
        nameof(IsWarning), typeof(bool), typeof(StatusLine), new PropertyMetadata(false, (d, _) => ((StatusLine)d).Update()));

    private static readonly Brush OnBrush = Frozen(Color.FromRgb(0x6C, 0xCB, 0x5F));
    private static readonly Brush OffBrush = Frozen(Color.FromRgb(0x6B, 0x6B, 0x6B));
    private static readonly Brush WarnBrush = Frozen(Color.FromRgb(0xFC, 0xE1, 0x00));

    private readonly Ellipse _dot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 8, 0) };
    private readonly TextBlock _text = new() { FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _note = new() { FontSize = 12, Margin = new Thickness(8, 0, 0, 0) };

    public StatusLine()
    {
        _note.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorTertiaryBrush");
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(_note, 2);
        grid.Children.Add(_dot);
        grid.Children.Add(_text);
        grid.Children.Add(_note);
        Content = grid;
        Update();
    }

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Note { get => (string)GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    public bool IsOn { get => (bool)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public bool IsWarning { get => (bool)GetValue(IsWarningProperty); set => SetValue(IsWarningProperty, value); }

    private void Update()
    {
        _text.Text = Text ?? "";
        _note.Text = Note ?? "";
        _dot.Fill = IsWarning ? WarnBrush : IsOn ? OnBrush : OffBrush;
        if (IsOn || IsWarning) _text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        else _text.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
