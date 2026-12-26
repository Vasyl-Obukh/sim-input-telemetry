using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using SkiaSharp;

namespace PedalOverlay.Render;

/// <summary>
/// Draws the input widget. Layout is computed in logical pixels and multiplied by a scale factor,
/// so the same code produces the desktop window and the (higher resolution) VR texture.
/// Not thread-safe: use one instance per render thread.
/// </summary>
public sealed class WidgetRenderer : IDisposable
{
    public const float Height = 230f;
    private const float Pad = 14f, Gap = 14f, BarWidth = 22f, BarPitch = 30f, InfoWidth = 150f, Radius = 16f;
    /// <summary>How long the FFB bar stays in the clip color after the last clipping sample, so short clips are visible.</summary>
    private const double ClipHoldSeconds = 0.3;
    /// <summary>ABS/TC lights stay on this long after the last active sample, so short pulses are visible.</summary>
    private const double AidHoldSeconds = 0.15;
    /// <summary>ABS (left) and TC (right) light columns on the sides of the wheel section.</summary>
    private const float AidLightWidth = 14f, AidLightGap = 10f, AidLabelHeight = 16f;
    private const int AidSegments = 7;
    private static readonly SKColor TcColor = new(0x4D, 0xAB, 0xF7);

    private readonly InputFrame[] _samples = new InputFrame[16384];
    private readonly InputFrame[] _recent = new InputFrame[512];
    private readonly WheelIcons _wheel = new();
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _line = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
    private readonly SKPaint _glow = new() { IsAntialias = true, Style = SKPaintStyle.Fill, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5f) };
    private readonly SKPaint _grid = new() { IsAntialias = false, Style = SKPaintStyle.Stroke, Color = new SKColor(255, 255, 255, 20) };
    private readonly SKPathBuilder _path = new();
    private readonly SKTypeface _display = SKTypeface.FromFamilyName("Bahnschrift", SKFontStyleWeight.SemiBold, SKFontStyleWidth.SemiCondensed, SKFontStyleSlant.Upright) ?? SKTypeface.Default;
    private readonly SKTypeface _mono = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold) ?? SKTypeface.Default;
    private readonly SKFont _font = new() { Edging = SKFontEdging.Antialias, Subpixel = true };
    private readonly Dictionary<string, SKColor> _colorCache = new();

    /// <summary>Unscaled widget size for a config.</summary>
    public static SKSize Measure(WidgetConfig cfg)
    {
        var sections = Sections(cfg);
        if (sections.Count == 0) return new SKSize(220, Height);
        float w = Pad * 2 + sections.Sum(s => s.Width) + Gap * (sections.Count - 1);
        return new SKSize(w, Height);
    }

    public static SKSizeI MeasurePixels(WidgetConfig cfg, float scale)
    {
        var s = Measure(cfg);
        return new SKSizeI(Math.Max(1, (int)Math.Ceiling(s.Width * scale)), Math.Max(1, (int)Math.Ceiling(s.Height * scale)));
    }

    private enum SectionKind { Traces, Bars, WheelInfo }

    private readonly record struct Section(SectionKind Kind, float Width);

    private static List<Section> Sections(WidgetConfig cfg)
    {
        var list = new List<Section>(3);
        if (cfg.Traces.Show) list.Add(new(SectionKind.Traces, cfg.Traces.Width));
        int bars = BarCount(cfg.Bars);
        if (cfg.Bars.Show && bars > 0) list.Add(new(SectionKind.Bars, bars * BarPitch - (BarPitch - BarWidth)));
        if (cfg.Wheel.Show || cfg.Info.Any)
            list.Add(new(SectionKind.WheelInfo, InfoWidth + (cfg.Info.AidLights ? 2 * (AidLightWidth + AidLightGap) : 0)));
        return list;
    }

    private static int BarCount(BarsConfig b) => (b.Throttle ? 1 : 0) + (b.Brake ? 1 : 0) + (b.Clutch ? 1 : 0) + (b.Ffb ? 1 : 0);

    /// <param name="EditHint">Key help shown in the edit banner; parts separated by "  ·  " are dropped from the end
    /// (keeping the last one) when the widget is too narrow.</param>
    public sealed record RenderOptions(bool EditMode, string? EditLabel, string? StatusText, string? EditHint = null);

    /// <summary>Draws the widget into <paramref name="canvas"/> starting at (0,0), sized by <see cref="MeasurePixels"/>.</summary>
    public void Render(SKCanvas canvas, WidgetConfig cfg, InputHistory history, float scale, RenderOptions options)
    {
        double now = Clock.Now;
        var colors = cfg.Colors;
        var size = Measure(cfg);
        canvas.Clear(SKColors.Transparent);
        canvas.Save();
        canvas.Scale(scale);

        // Background
        var bg = Color(colors.Background).WithAlpha((byte)(Math.Clamp(cfg.BackgroundOpacity, 0, 1) * 255));
        _fill.Color = bg;
        var bounds = new SKRect(0, 0, size.Width, size.Height);
        canvas.DrawRoundRect(bounds, Radius, Radius, _fill);

        bool hasLatest = history.TryGetLatest(out var cur);
        bool stale = !hasLatest || now - cur.Time > 1.0;
        if (stale) cur = default;

        var recent = stale ? default : ScanRecent(history, now, cur);

        float x = Pad;
        float y = Pad, h = Height - Pad * 2;
        foreach (var section in Sections(cfg))
        {
            switch (section.Kind)
            {
                case SectionKind.Traces: DrawTraces(canvas, cfg, history, now, x, y, section.Width, h); break;
                case SectionKind.Bars: DrawBars(canvas, cfg, cur, recent.Clipping, x, y, h); break;
                case SectionKind.WheelInfo: DrawWheelInfo(canvas, cfg, cur, recent, x, y, section.Width, h); break;
            }
            x += section.Width + Gap;
        }

        if (stale || options.StatusText is not null)
        {
            string text = options.StatusText ?? "No input";
            _font.Typeface = _mono;
            _font.Size = 13;
            float tw = _font.MeasureText(text);
            float pillW = Math.Min(tw + 20, size.Width - 20);
            var pill = SKRect.Create((size.Width - pillW) / 2, size.Height / 2 - 14, pillW, 28);
            _fill.Color = new SKColor(0, 0, 0, 170);
            canvas.DrawRoundRect(pill, 8, 8, _fill);
            _fill.Color = Color(colors.Text);
            canvas.Save();
            canvas.ClipRect(pill);
            canvas.DrawText(text, pill.MidX, pill.MidY + 5, SKTextAlign.Center, _font, _fill);
            canvas.Restore();
        }

        if (options.EditMode) DrawEditMode(canvas, bounds, now, options);

        canvas.Restore();
    }

    private static readonly SKColor EditOrange = new(0xFF, 0x7A, 0x3D);

    /// <summary>
    /// Edit mode: a pulsing orange border plus a banner across the top with the label and key help,
    /// so it's obvious in the headset that the numpad now moves the widget.
    /// </summary>
    private void DrawEditMode(SKCanvas canvas, SKRect bounds, double now, RenderOptions options)
    {
        float pulse = 0.5f + 0.5f * MathF.Sin((float)(now * Math.PI * 2 * 1.2));
        _line.Color = EditOrange.WithAlpha((byte)(130 + 125 * pulse));
        _line.StrokeWidth = 4;
        canvas.DrawRoundRect(SKRect.Inflate(bounds, -2f, -2f), Radius, Radius, _line);

        const float bannerH = 26, inset = 8;
        var banner = SKRect.Create(bounds.Left + inset, bounds.Top + inset, bounds.Width - inset * 2, bannerH);
        _fill.Color = new SKColor(0x0B, 0x0D, 0x11, 235);
        canvas.DrawRoundRect(banner, 7, 7, _fill);

        _font.Typeface = _mono;
        _font.Size = 13;
        string label = options.EditLabel ?? "EDIT";
        float tagW = _font.MeasureText(label) + 16;
        var tag = SKRect.Create(banner.Left, banner.Top, Math.Min(tagW, banner.Width), bannerH);
        _fill.Color = EditOrange;
        canvas.DrawRoundRect(tag, 7, 7, _fill);
        _fill.Color = new SKColor(0x0B, 0x0D, 0x11);
        canvas.DrawText(label, tag.MidX, tag.MidY + 4.5f, SKTextAlign.Center, _font, _fill);

        if (string.IsNullOrEmpty(options.EditHint)) return;
        _font.Typeface = _mono;
        _font.Size = 12;
        float room = banner.Right - tag.Right - 20;
        var parts = options.EditHint.Split("  ·  ").ToList();
        string hint = options.EditHint;
        while (parts.Count > 1 && _font.MeasureText(hint) > room)
        {
            parts.RemoveAt(parts.Count - 2);
            hint = string.Join("  ·  ", parts);
        }
        if (_font.MeasureText(hint) > room) return;
        _fill.Color = new SKColor(0xF3, 0xD9, 0xC9);
        canvas.DrawText(hint, tag.Right + 10, banner.MidY + 4, SKTextAlign.Left, _font, _fill);
    }

    private void DrawTraces(SKCanvas c, WidgetConfig cfg, InputHistory history, double now, float x, float y, float w, float h)
    {
        var t = cfg.Traces;
        float th = h;

        _grid.StrokeWidth = 1;
        for (int i = 0; i <= 4; i++)
        {
            float gy = y + th * i / 4f;
            c.DrawLine(x, gy, x + w, gy, _grid);
        }

        double since = now - t.Seconds;
        int n = history.CopySince(since, _samples);
        if (n < 2) return;
        var span = _samples.AsSpan(0, n);

        float X(double time) => x + (float)((time - since) / t.Seconds) * w;
        float Y(float v) => y + th - v * th;

        c.Save();
        c.ClipRect(new SKRect(x, y - 4, x + w, y + h + 2));
        _line.StrokeWidth = t.LineWidth;

        // FFB first, so the pedal traces stay on top of it.
        if (t.Ffb) DrawFfb(c, span, X, Y, Color(cfg.Colors.Ffb));
        if (t.Steering) DrawChannel(c, span, X, s => Y((s.Steering + 1f) / 2f), Color(cfg.Colors.Steering));
        if (t.Clutch) DrawChannel(c, span, X, s => Y(s.Clutch), Color(cfg.Colors.Clutch));
        if (t.Throttle) DrawChannel(c, span, X, s => Y(s.Throttle), Color(cfg.Colors.Throttle));
        if (t.Brake) DrawChannel(c, span, X, s => Y(s.Brake), Color(cfg.Colors.Brake));

        if (t.AbsMarkers && t.Brake) DrawAbs(c, span, X, Y, Color(cfg.Colors.Abs));
        c.Restore();
    }

    private void DrawChannel(SKCanvas c, ReadOnlySpan<InputFrame> s, Func<double, float> px, Func<InputFrame, float> py, SKColor color)
    {
        _path.Reset();
        float lastX = px(s[0].Time), lastY = py(s[0]);
        _path.MoveTo(lastX, lastY);
        // Skip points that land within a pixel of the previous one; at 250 Hz most samples overlap.
        for (int i = 1; i < s.Length; i++)
        {
            float x = px(s[i].Time), y = py(s[i]);
            if (i < s.Length - 1 && Math.Abs(x - lastX) < 0.75f && Math.Abs(y - lastY) < 0.75f) continue;
            _path.LineTo(x, y);
            lastX = x;
            lastY = y;
        }
        _line.Color = color;
        using var path = _path.Detach();
        c.DrawPath(path, _line);
    }

    /// <summary>FFB output magnitude (0 = no force, top = full scale), drawn only where the game reports it.</summary>
    private void DrawFfb(SKCanvas c, ReadOnlySpan<InputFrame> s, Func<double, float> px, Func<float, float> py, SKColor color)
    {
        float baseWidth = _line.StrokeWidth;
        _line.StrokeWidth = baseWidth * 0.8f;
        int i = 0;
        while (i < s.Length)
        {
            if (!s[i].HasFfb) { i++; continue; }
            int start = i;
            while (i < s.Length && s[i].HasFfb) i++;
            if (i - start >= 2) DrawChannel(c, s[start..i], px, f => py(Math.Abs(f.Ffb)), color);
        }
        _line.StrokeWidth = baseWidth;
    }

    /// <summary>Re-colors the brake trace where ABS was active.</summary>
    private void DrawAbs(SKCanvas c, ReadOnlySpan<InputFrame> s, Func<double, float> px, Func<float, float> py, SKColor color)
    {
        float baseWidth = _line.StrokeWidth;
        _line.StrokeWidth = baseWidth + 1.5f;
        _line.Color = color;
        int i = 0;
        while (i < s.Length)
        {
            if (s[i].Abs != AidActivity.Active) { i++; continue; }
            int start = i;
            while (i < s.Length && s[i].Abs == AidActivity.Active) i++;
            int end = i - 1;

            float x0 = px(s[start].Time);
            _path.Reset();
            _path.MoveTo(x0, py(s[start].Brake));
            for (int k = start + 1; k <= end; k++) _path.LineTo(px(s[k].Time), py(s[k].Brake));
            if (start == end) _path.LineTo(x0 + 1.5f, py(s[start].Brake));
            using var path = _path.Detach();
            c.DrawPath(path, _line);
        }
        _line.StrokeWidth = baseWidth;
    }

    private readonly record struct Recent(bool Clipping, AidActivity Abs, AidActivity Tc);

    /// <summary>FFB clipping and ABS/TC state over the last moment, so brief events stay visible a little longer.</summary>
    private Recent ScanRecent(InputHistory history, double now, in InputFrame cur)
    {
        int n = history.CopySince(now - Math.Max(ClipHoldSeconds, AidHoldSeconds), _recent);
        bool clip = false;
        AidActivity abs = cur.Abs, tc = cur.Tc;
        for (int i = 0; i < n; i++)
        {
            ref readonly var f = ref _recent[i];
            if (f.FfbClipping && f.Time >= now - ClipHoldSeconds) clip = true;
            if (f.Time < now - AidHoldSeconds) continue;
            if (Rank(f.Abs) > Rank(abs)) abs = f.Abs;
            if (Rank(f.Tc) > Rank(tc)) tc = f.Tc;
        }
        return new Recent(clip, abs, tc);
    }

    private static int Rank(AidActivity a) => a switch
    {
        AidActivity.Active => 2,
        AidActivity.Inactive => 1,
        _ => 0,
    };

    private void DrawBars(SKCanvas c, WidgetConfig cfg, in InputFrame cur, bool ffbClipping, float x, float y, float h)
    {
        var b = cfg.Bars;
        float labelH = b.Percent ? 18 : 0;
        float bh = h - labelH;
        // Value < 0 means "no data": empty bar with a dash instead of a percentage.
        var bars = new List<(float Value, SKColor Color)>(4);
        if (b.Clutch) bars.Add((cur.Clutch, Color(cfg.Colors.Clutch)));
        if (b.Brake) bars.Add((cur.Brake, cur.AbsOn && cfg.Traces.AbsMarkers ? Color(cfg.Colors.Abs) : Color(cfg.Colors.Brake)));
        if (b.Throttle) bars.Add((cur.Throttle, Color(cfg.Colors.Throttle)));
        if (b.Ffb) bars.Add((cur.HasFfb ? Math.Abs(cur.Ffb) : -1f, ffbClipping ? Color(cfg.Colors.FfbClip) : Color(cfg.Colors.Ffb)));

        _font.Typeface = _mono;
        _font.Size = 12;
        for (int i = 0; i < bars.Count; i++)
        {
            float bx = x + i * BarPitch;
            bool noData = bars[i].Value < 0;
            _fill.Color = new SKColor(255, 255, 255, (byte)(noData ? 8 : 18));
            c.DrawRoundRect(SKRect.Create(bx, y, BarWidth, bh), 4, 4, _fill);
            float v = Math.Clamp(bars[i].Value, 0, 1);
            if (v > 0.002f)
            {
                _fill.Color = bars[i].Color;
                c.DrawRoundRect(SKRect.Create(bx, y + bh - bh * v, BarWidth, bh * v), 4, 4, _fill);
            }
            if (b.Percent)
            {
                _fill.Color = Color(cfg.Colors.Text);
                c.DrawText(noData ? "–" : ((int)Math.Round(v * 100)).ToString(), bx + BarWidth / 2, y + h - 3, SKTextAlign.Center, _font, _fill);
            }
        }
    }

    /// <summary>
    /// Wheel icon angle in degrees. Order: the game's own wheel range (LMU, RaceRoom report input across the
    /// physical range), then the physical wheel read from the wheelbase, then the game's steering value.
    /// The last one is off in games that normalize steering to the car's lock (AC, ACC).
    /// </summary>
    public static float WheelAngle(WheelConfig wheel, in InputFrame cur)
    {
        if (wheel.UseGameRotation && cur.SteeringRangeDeg > 0) return cur.Steering * cur.SteeringRangeDeg / 2f;
        if (cur.HasWheelSteering) return cur.WheelSteering * wheel.RotationDeg / 2f;
        return cur.Steering * wheel.RotationDeg / 2f;
    }

    private void DrawWheelInfo(SKCanvas c, WidgetConfig cfg, in InputFrame cur, Recent recent, float x, float y, float w, float h)
    {
        var info = cfg.Info;
        bool wheel = cfg.Wheel.Show;
        var text = Color(cfg.Colors.Text);
        if (info.AidLights)
        {
            DrawAidColumn(c, "ABS", recent.Abs, x, y, y + h, Color(cfg.Colors.Abs), text);
            DrawAidColumn(c, "TC", recent.Tc, x + w - AidLightWidth, y, y + h, TcColor, text);
            x += AidLightWidth + AidLightGap;
            w -= 2 * (AidLightWidth + AidLightGap);
        }

        float cx = x + w / 2;
        float footer = info.Speed ? 18 : 0;
        float cy = y + (h - footer) / 2;
        float r = Math.Min(w / 2 - 6, (h - footer) / 2 - 6);

        if (wheel)
        {
            c.Save();
            c.Translate(cx, cy);
            c.RotateDegrees(WheelAngle(cfg.Wheel, cur));
            _wheel.Draw(c, cfg.Wheel, r, 1f, Color(cfg.Colors.Wheel), Color(cfg.Colors.Steering));
            c.Restore();
        }

        if (info.Gear && cur.HasGear)
        {
            string gear = cur.Gear switch { < 0 => "R", 0 => "N", _ => cur.Gear.ToString() };
            _font.Typeface = _display;
            _font.Size = wheel ? 30 : 64;
            float gy = cy + _font.Size * 0.36f;
            if (wheel)
            {
                // Dark backing so the gear stays readable over the wheel graphic.
                _fill.Color = new SKColor(0x11, 0x14, 0x1A, 220);
                c.DrawCircle(cx, gy - _font.Size * 0.36f, _font.Size * 0.62f, _fill);
            }
            _fill.Color = text;
            c.DrawText(gear, cx, gy, SKTextAlign.Center, _font, _fill);
        }

        float fy = y + h;
        if (info.Speed && cur.HasSpeed)
        {
            bool mph = info.Units == SpeedUnit.Mph;
            int speed = (int)Math.Round(mph ? cur.SpeedKmh * 0.621371f : cur.SpeedKmh);
            _font.Typeface = _mono;
            _font.Size = 14;
            _fill.Color = text.WithAlpha(190);
            c.DrawText($"{speed} {(mph ? "mph" : "km/h")}", cx, fy - 3, SKTextAlign.Center, _font, _fill);
        }
    }

    /// <summary>
    /// A column of lights like a race car's traction display: all segments lit while the aid works,
    /// dim otherwise; unsupported is nearly invisible.
    /// </summary>
    private void DrawAidColumn(SKCanvas c, string label, AidActivity state, float x, float top, float bottom, SKColor on, SKColor text)
    {
        bool lit = state == AidActivity.Active;
        float columnH = bottom - top - AidLabelHeight;
        const float segGap = 4f;
        float segH = (columnH - segGap * (AidSegments - 1)) / AidSegments;

        if (lit)
        {
            _glow.Color = on.WithAlpha(140);
            c.DrawRoundRect(SKRect.Create(x - 2, top - 2, AidLightWidth + 4, columnH + 4), 6, 6, _glow);
        }
        for (int i = 0; i < AidSegments; i++)
        {
            var seg = SKRect.Create(x, top + i * (segH + segGap), AidLightWidth, segH);
            _fill.Color = lit ? on : new SKColor(255, 255, 255, (byte)(state == AidActivity.Unsupported ? 8 : 22));
            c.DrawRoundRect(seg, 3, 3, _fill);
        }

        _font.Typeface = _mono;
        _font.Size = 11;
        _fill.Color = lit ? on : text.WithAlpha((byte)(state == AidActivity.Unsupported ? 50 : 130));
        c.DrawText(label, x + AidLightWidth / 2, bottom - 3, SKTextAlign.Center, _font, _fill);
    }

    private SKColor Color(string hex)
    {
        if (_colorCache.TryGetValue(hex, out var c)) return c;
        if (!SKColor.TryParse(hex, out c)) c = SKColors.Magenta;
        _colorCache[hex] = c;
        return c;
    }

    public void Dispose()
    {
        _wheel.Dispose();
        _fill.Dispose();
        _glow.Dispose();
        _line.Dispose();
        _grid.Dispose();
        _path.Dispose();
        _font.Dispose();
    }
}
