using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using PedalOverlay.Core.Profiles;

namespace PedalOverlay.App.Pages;

public partial class WidgetPage : UserControl, ISettingsPage, IDisposable
{
    private static readonly Brush LiveBadge = Frozen(Color.FromArgb(0x24, 0x6C, 0xCB, 0x5F)), LiveDot = Frozen(Color.FromRgb(0x6C, 0xCB, 0x5F)), LiveText = Frozen(Color.FromRgb(0x8F, 0xDB, 0x84));
    private static readonly Brush DemoBadge = Frozen(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), DemoDot = Frozen(Color.FromRgb(0x9D, 0x9D, 0x9D)), DemoText = Frozen(Color.FromRgb(0xC5, 0xC5, 0xC5));

    private readonly SettingsContext _ctx;
    private Window? _window;

    public WidgetPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();

        WheelIconCombo.ItemsSource = new List<Choice<WheelIcon>>
        {
            new(WheelIcon.Formula, "Formula"),
            new(WheelIcon.Round, "Round"),
            new(WheelIcon.Custom, "Custom image"),
        };
        UnitsCombo.ItemsSource = new List<Choice<SpeedUnit>> { new(SpeedUnit.Kmh, "km/h"), new(SpeedUnit.Mph, "mph") };

        var sink = ctx.Host.PreviewSink;
        Preview.Source = sink.Bitmap;
        sink.BitmapChanged += OnBitmapChanged;
        Loaded += OnLoaded;
        Unloaded += (_, _) => { if (_window is not null) _window.DpiChanged -= OnDpiChanged; };
        Refresh();
    }

    public void Refresh()
    {
        EditKeys.Keys = _ctx.Settings.Hotkeys.ToggleEdit;
        bool live = _ctx.PreviewLive;
        Badge.Background = live ? LiveBadge : DemoBadge;
        BadgeDot.Fill = live ? LiveDot : DemoDot;
        BadgeText.Foreground = live ? LiveText : DemoText;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _window = Window.GetWindow(this);
        if (_window is not null) _window.DpiChanged += OnDpiChanged;
        UpdatePreviewScale();
    }

    private void OnDpiChanged(object sender, DpiChangedEventArgs e) => UpdatePreviewScale();

    private void UpdatePreviewScale()
    {
        // Render the preview at the monitor's pixel density so it's sharp.
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _ctx.Host.PreviewSink.DpiScale = dpi;
        _ctx.Host.PreviewSink.PixelScale = (float)dpi;
    }

    private void OnBitmapChanged() => Preview.Source = _ctx.Host.PreviewSink.Bitmap;

    private void OnToggleEdit(object sender, RoutedEventArgs e)
    {
        _ctx.Host.ToggleEdit();
        _ctx.Refresh();
    }

    private void OnBrowseWheelImage(object sender, RoutedEventArgs e)
    {
        var p = _ctx.Selected;
        var dlg = new OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.svg)|*.png;*.jpg;*.jpeg;*.svg|All files|*.*" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        p.Widget.Wheel.CustomImage = dlg.FileName;
        p.Widget.Wheel.Icon = WheelIcon.Custom;
    }

    public void Dispose() => _ctx.Host.PreviewSink.BitmapChanged -= OnBitmapChanged;

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
