using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PedalOverlay.Core.Profiles;

namespace PedalOverlay.App;

/// <summary>
/// Borderless, transparent, always-on-top window that shows the widget on the desktop (for flat-screen
/// play or as a check outside VR). Click-through except in edit mode, where it can be dragged.
/// </summary>
public sealed class DesktopOverlayWindow : Window
{
    private readonly DesktopFrameSink _sink;
    private readonly Image _image = new() { Stretch = Stretch.None, SnapsToDevicePixels = true };
    private DesktopPlacement? _placement;
    private IntPtr _hwnd;
    private bool _editMode;
    private bool _applyingPlacement;

    public DesktopOverlayWindow(DesktopFrameSink sink)
    {
        _sink = sink;
        Title = "Pedal Overlay";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = _image;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);

        _sink.BitmapChanged += () => _image.Source = _sink.Bitmap;
        SourceInitialized += OnSourceInitialized;
        DpiChanged += (_, e) => _sink.DpiScale = e.NewDpi.DpiScaleX;
        LocationChanged += OnLocationChanged;
        MouseLeftButtonDown += (_, e) =>
        {
            if (_editMode && e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _sink.DpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        ApplyClickThrough();
    }

    public void Bind(DesktopPlacement placement)
    {
        if (_placement is not null) _placement.PropertyChanged -= OnPlacementChanged;
        _placement = placement;
        _placement.PropertyChanged += OnPlacementChanged;
        ApplyPlacement();
    }

    public void SetEditMode(bool edit)
    {
        _editMode = edit;
        ApplyClickThrough();
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        const long always = Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_LAYERED;
        if (_editMode)
            Native.SetExStyle(_hwnd, always, Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE);
        else
            Native.SetExStyle(_hwnd, always | Native.WS_EX_TRANSPARENT, 0);
    }

    private void OnPlacementChanged(object? sender, PropertyChangedEventArgs e) => ApplyPlacement();

    private void ApplyPlacement()
    {
        if (_placement is null) return;
        _applyingPlacement = true;
        Left = _placement.X;
        Top = _placement.Y;
        _applyingPlacement = false;
    }

    private void OnLocationChanged(object? sender, EventArgs e)
    {
        if (_applyingPlacement || _placement is null) return;
        _placement.X = Math.Round(Left);
        _placement.Y = Math.Round(Top);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Only hidden; the app owns its lifetime.
        e.Cancel = true;
        Hide();
    }
}
