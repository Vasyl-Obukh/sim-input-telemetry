using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SkiaSharp;

namespace PedalOverlay.App;

/// <summary>
/// Hands rendered frames from the render thread to WPF. One sink feeds the desktop overlay window,
/// another the preview in the settings window.
/// </summary>
public sealed class DesktopFrameSink
{
    private readonly Dispatcher _dispatcher;
    private readonly object _lock = new();
    private byte[] _buffer = [];
    private int _width, _height, _stride;
    private double _dpi = 1;
    private volatile bool _pending;
    private volatile bool _wanted;
    private volatile float _pixelScale = 1;

    public DesktopFrameSink(Dispatcher dispatcher) => _dispatcher = dispatcher;

    /// <summary>UI thread only.</summary>
    public WriteableBitmap? Bitmap { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="Bitmap"/> is replaced (size change).</summary>
    public event Action? BitmapChanged;

    /// <summary>Whether anything is currently showing desktop frames.</summary>
    public bool Wanted { get => _wanted; set => _wanted = value; }

    /// <summary>Widget scale times monitor DPI scale; set by the UI.</summary>
    public float PixelScale { get => _pixelScale; set => _pixelScale = Math.Clamp(value, 0.25f, 8f); }

    public double DpiScale
    {
        get { lock (_lock) return _dpi; }
        set { lock (_lock) _dpi = value; }
    }

    public bool WantsFrame => _wanted && !_pending;

    /// <summary>Render thread: copies the frame and schedules the UI update.</summary>
    public void Publish(SKBitmap frame)
    {
        lock (_lock)
        {
            int bytes = frame.RowBytes * frame.Height;
            if (_buffer.Length != bytes) _buffer = new byte[bytes];
            Marshal.Copy(frame.GetPixels(), _buffer, 0, bytes);
            _width = frame.Width;
            _height = frame.Height;
            _stride = frame.RowBytes;
        }
        _pending = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Render, Apply);
    }

    private void Apply()
    {
        try
        {
            lock (_lock)
            {
                if (_width == 0) return;
                bool replaced = false;
                double dpi = 96 * _dpi;
                if (Bitmap is null || Bitmap.PixelWidth != _width || Bitmap.PixelHeight != _height || Math.Abs(Bitmap.DpiX - dpi) > 0.01)
                {
                    Bitmap = new WriteableBitmap(_width, _height, dpi, dpi, PixelFormats.Pbgra32, null);
                    replaced = true;
                }
                Bitmap.WritePixels(new Int32Rect(0, 0, _width, _height), _buffer, _stride, 0);
                if (replaced) BitmapChanged?.Invoke();
            }
        }
        finally
        {
            _pending = false;
        }
    }
}
