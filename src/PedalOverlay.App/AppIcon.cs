using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PedalOverlay.App;

/// <summary>
/// The app icon (three pedal bars on a rounded square), drawn in code for the tray and title bar.
/// app.ico, used for the exe and installer, is generated from it by tools/app-icon.
/// </summary>
public static class AppIcon
{
    public static readonly Color Background = Color.FromRgb(0x60, 0xCD, 0xFF);

    /// <summary>Renders the icon at <paramref name="pixels"/> × <paramref name="pixels"/>.</summary>
    public static BitmapSource Render(int pixels)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            double s = pixels / 16.0;
            var bg = new SolidColorBrush(Background);
            dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, pixels, pixels), 4 * s, 4 * s);
            var bar = Brushes.Black;
            dc.DrawRoundedRectangle(bar, null, new Rect(3.5 * s, 7 * s, 2 * s, 6 * s), s, s);
            dc.DrawRoundedRectangle(bar, null, new Rect(7 * s, 3.5 * s, 2 * s, 9.5 * s), s, s);
            dc.DrawRoundedRectangle(bar, null, new Rect(10.5 * s, 5.5 * s, 2 * s, 7.5 * s), s, s);
        }
        var bmp = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}
