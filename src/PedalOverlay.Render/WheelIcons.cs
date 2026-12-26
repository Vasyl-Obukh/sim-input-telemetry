using PedalOverlay.Core.Profiles;
using SkiaSharp;
using Svg.Skia;

namespace PedalOverlay.Render;

/// <summary>
/// Steering wheel icons, drawn around the origin. The built-in wheels are pictures rendered by
/// tools/wheel-art and embedded in the assembly. Custom images are drawn
/// fitted into the wheel's square, with a top-center marker at -r.
/// </summary>
public sealed class WheelIcons : IDisposable
{
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    private string? _customPath;
    private DateTime _customStamp;
    private SKImage? _customImage;
    private SKSvg? _customSvg;

    private static readonly Dictionary<WheelIcon, string> PhotoResources = new()
    {
        [WheelIcon.Formula] = "generic-formula.png",
        [WheelIcon.Round] = "generic-round.png",
    };
    private readonly Dictionary<WheelIcon, SKImage?> _photos = [];
    // Composites per icon, pixel size and rim color. VR, the desktop window and the settings preview draw at
    // different sizes in the same frame, so a single slot would be rebuilt several times per frame.
    private readonly Dictionary<(WheelIcon Icon, int Px, SKColor Rim), SKImage> _composites = [];
    private const int MaxComposites = 8;

    /// <summary>Draws the icon centered at the canvas origin. <paramref name="s"/> is the global pixel scale.</summary>
    public void Draw(SKCanvas c, WheelConfig cfg, float r, float s, SKColor rim, SKColor marker)
    {
        switch (cfg.Icon)
        {
            case WheelIcon.Custom:
                if (!Custom(c, cfg.CustomImage, r))
                    Placeholder(c, r, s);
                _fill.Color = marker;
                c.DrawRect(-2.5f * s, -r - 5 * s, 5 * s, 10 * s, _fill);
                return;
            default:
                // The pictures carry their own top marking (stripe, shift lights), so no extra marker.
                if (!Photo(c, cfg.Icon, r, rim))
                    Placeholder(c, r, s);
                return;
        }
    }

    /// <summary>
    /// Draws a built-in picture fitted into the wheel's square, with a thin halo in the rim color so the
    /// black wheel stays visible on a dark background. The composite is cached per icon, pixel size and color.
    /// </summary>
    private bool Photo(SKCanvas c, WheelIcon icon, float r, SKColor rim)
    {
        var src = LoadPhoto(icon);
        if (src is null) return false;

        // Device pixels per logical unit; the column length is unaffected by the steering rotation.
        var m = c.TotalMatrix;
        float deviceScale = MathF.Sqrt(m.ScaleX * m.ScaleX + m.SkewY * m.SkewY);
        int px = Math.Clamp((int)MathF.Round(2 * r * deviceScale), 16, 1024);
        var key = (icon, px, rim);
        if (!_composites.TryGetValue(key, out var composite))
        {
            // Resizing in edit mode creates a new size per step; start over rather than grow without limit.
            if (_composites.Count >= MaxComposites) ClearComposites();
            composite = Compose(src, px, rim);
            _composites[key] = composite;
        }
        c.DrawImage(composite, new SKRect(-r, -r, r, r), new SKSamplingOptions(SKFilterMode.Linear), null);
        return true;
    }

    private SKImage? LoadPhoto(WheelIcon icon)
    {
        if (_photos.TryGetValue(icon, out var cached)) return cached;
        SKImage? image = null;
        if (PhotoResources.TryGetValue(icon, out var name))
        {
            using var stream = typeof(WheelIcons).Assembly.GetManifestResourceStream("PedalOverlay.Render.Wheels." + name);
            if (stream is not null)
            {
                using var data = SKData.Create(stream);
                image = data is null ? null : SKImage.FromEncodedData(data);
            }
        }
        _photos[icon] = image;
        return image;
    }

    private static SKImage Compose(SKImage src, int px, SKColor rim)
    {
        using var surface = SKSurface.Create(new SKImageInfo(px, px, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        float halo = Math.Max(1f, px / 150f);
        var dest = SKRect.Create(px, px);
        dest.Inflate(-halo, -halo);
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);

        using (var tint = SKColorFilter.CreateBlendMode(rim.WithAlpha(150), SKBlendMode.SrcIn))
        using (var dilate = SKImageFilter.CreateDilate(halo, halo))
        using (var haloPaint = new SKPaint { ColorFilter = tint, ImageFilter = dilate })
            c.DrawImage(src, dest, sampling, haloPaint);
        c.DrawImage(src, dest, sampling, null);
        return surface.Snapshot();
    }



    private void Placeholder(SKCanvas c, float r, float s)
    {
        _stroke.Color = new SKColor(0x8D, 0x95, 0xA3);
        _stroke.StrokeWidth = 2 * s;
        using var dash = SKPathEffect.CreateDash([6 * s, 5 * s], 0);
        _stroke.PathEffect = dash;
        c.DrawCircle(0, 0, r, _stroke);
        _stroke.PathEffect = null;
    }

    private bool Custom(SKCanvas c, string? path, float r)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;
        LoadCustom(path);
        var dest = new SKRect(-r, -r, r, r);

        if (_customImage is not null)
        {
            c.DrawImage(_customImage, Fit(_customImage.Width, _customImage.Height, dest), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), null);
            return true;
        }
        if (_customSvg?.Picture is { } pic)
        {
            var b = pic.CullRect;
            if (b.Width <= 0 || b.Height <= 0) return false;
            var fit = Fit(b.Width, b.Height, dest);
            c.Save();
            c.Translate(fit.Left, fit.Top);
            c.Scale(fit.Width / b.Width, fit.Height / b.Height);
            c.Translate(-b.Left, -b.Top);
            c.DrawPicture(pic);
            c.Restore();
            return true;
        }
        return false;
    }

    private void LoadCustom(string path)
    {
        var stamp = File.GetLastWriteTimeUtc(path);
        if (path == _customPath && stamp == _customStamp) return;
        ClearCustom();
        _customPath = path;
        _customStamp = stamp;
        try
        {
            if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            {
                _customSvg = new SKSvg();
                _customSvg.Load(path);
            }
            else
            {
                using var data = SKData.Create(path);
                _customImage = data is null ? null : SKImage.FromEncodedData(data);
            }
        }
        catch (Exception)
        {
            ClearCustom();
            _customPath = path;
            _customStamp = stamp;
        }
    }

    private static SKRect Fit(float w, float h, SKRect dest)
    {
        float scale = Math.Min(dest.Width / w, dest.Height / h);
        float fw = w * scale, fh = h * scale;
        return SKRect.Create(dest.MidX - fw / 2, dest.MidY - fh / 2, fw, fh);
    }

    private void ClearCustom()
    {
        _customImage?.Dispose();
        _customImage = null;
        _customSvg?.Dispose();
        _customSvg = null;
        _customPath = null;
    }

    private void ClearComposites()
    {
        foreach (var image in _composites.Values) image.Dispose();
        _composites.Clear();
    }

    public void Dispose()
    {
        ClearCustom();
        ClearComposites();
        foreach (var image in _photos.Values) image?.Dispose();
        _photos.Clear();
        _stroke.Dispose();
        _fill.Dispose();
    }
}
