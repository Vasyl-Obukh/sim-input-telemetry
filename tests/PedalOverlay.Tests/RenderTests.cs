using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Render;
using PedalOverlay.Telemetry.Sources;
using SkiaSharp;

namespace PedalOverlay.Tests;

public class RenderTests
{
    /// <summary>Fills the history with the demo lap ending "now" so the traces have content.</summary>
    private static InputHistory DemoHistory(double seconds = 6, double endPhase = 5.0)
    {
        var h = new InputHistory(4096);
        double now = Clock.Now;
        // Pick a lap phase in the braking zone so ABS markers appear.
        double phaseOffset = endPhase - now % 14;
        for (double t = now - seconds; t <= now; t += 1.0 / 120)
        {
            var f = new InputFrame();
            DemoSource.Sample(t + phaseOffset, ref f);
            f.Time = t;
            h.Add(f);
        }
        return h;
    }

    public static IEnumerable<object[]> Icons() => Enum.GetValues<WheelIcon>().Select(i => new object[] { i });

    [Theory]
    [MemberData(nameof(Icons))]
    public void Renders_every_wheel_icon(WheelIcon icon)
    {
        var cfg = new WidgetConfig { Wheel = { Icon = icon } };
        var size = WidgetRenderer.MeasurePixels(cfg, 2f);
        using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var r = new WidgetRenderer())
            r.Render(canvas, cfg, DemoHistory(), 2f, new WidgetRenderer.RenderOptions(false, null, null));

        // Something was drawn: the background is semi-opaque and the throttle green appears somewhere.
        Assert.True(bmp.GetPixel(size.Width / 2, size.Height / 2).Alpha > 100);
        SaveArtifact(bmp, $"widget-{icon}.png");
    }

    [Theory]
    [InlineData("generic-formula.png")]
    [InlineData("generic-round.png")]
    public void Wheel_pictures_are_embedded_and_decode(string name)
    {
        using var stream = typeof(WheelIcons).Assembly.GetManifestResourceStream("PedalOverlay.Render.Wheels." + name);
        Assert.NotNull(stream);
        using var data = SKData.Create(stream);
        using var image = SKImage.FromEncodedData(data);
        Assert.NotNull(image);
        Assert.Equal(image.Width, image.Height);
    }

    [Fact]
    public void Wheel_angle_prefers_game_range_then_physical_wheel()
    {
        var wheel = new WheelConfig { RotationDeg = 900 };
        // AC: steering 1.0 = full car lock (say 180° each way); the wheelbase says the wheel is at 180°.
        var ac = new InputFrame { Steering = 1f, WheelSteering = 0.4f, HasWheelSteering = true };
        Assert.Equal(180f, WidgetRenderer.WheelAngle(wheel, ac), 3);

        var noDevice = new InputFrame { Steering = 0.5f };
        Assert.Equal(225f, WidgetRenderer.WheelAngle(wheel, noDevice), 3);

        var lmu = new InputFrame { Steering = 0.5f, SteeringRangeDeg = 540, WheelSteering = 0.1f, HasWheelSteering = true };
        Assert.Equal(135f, WidgetRenderer.WheelAngle(wheel, lmu), 3);
    }

    [Fact]
    public void Ffb_bar_turns_clip_color_only_while_clipping()
    {
        // Demo lap: the FFB clips at turn-in (about 6.7 s) and is well below full scale on the straight (12 s).
        Assert.Equal(SKColor.Parse(new WidgetConfig().Colors.FfbClip), FfbBarColor(endPhase: 6.7, "widget-ffb-clipping.png"));
        Assert.Equal(SKColor.Parse(new WidgetConfig().Colors.Ffb), FfbBarColor(endPhase: 12.0, "widget-ffb-normal.png"));
    }

    /// <summary>Renders traces + bars and returns the color in the middle of the bottom of the last (FFB) bar.</summary>
    private static SKColor FfbBarColor(double endPhase, string artifact)
    {
        var history = DemoHistory(6, endPhase);
        var cfg = new WidgetConfig { Wheel = { Show = false }, Info = { Gear = false, Speed = false, AidLights = false }, Traces = { Show = false } };
        var size = WidgetRenderer.MeasurePixels(cfg, 2f);
        using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var r = new WidgetRenderer())
            r.Render(canvas, cfg, history, 2f, new WidgetRenderer.RenderOptions(false, null, null));
        SaveArtifact(bmp, artifact);

        // Layout: Pad 14, bars at 30 px pitch, 22 px wide; percentage label takes the bottom 18 px.
        float scale = 2f;
        int x = (int)((14 + 3 * 30 + 11) * scale);
        int y = (int)((WidgetRenderer.Height - 14 - 18 - 4) * scale);
        return bmp.GetPixel(x, y).WithAlpha(255);
    }

    [Theory]
    [InlineData(4.0, true, false, "widget-abs-on.png")]   // braking zone: ABS working
    [InlineData(8.0, false, true, "widget-tc-on.png")]    // corner exit: TC working
    [InlineData(12.0, false, false, "widget-aids-off.png")] // straight: nothing
    public void Aid_light_columns_follow_abs_and_tc(double endPhase, bool abs, bool tc, string artifact)
    {
        var cfg = new WidgetConfig();
        var size = WidgetRenderer.MeasurePixels(cfg, 2f);
        using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var r = new WidgetRenderer())
            r.Render(canvas, cfg, DemoHistory(6, endPhase), 2f, new WidgetRenderer.RenderOptions(false, null, null));
        SaveArtifact(bmp, artifact);

        // Columns: ABS at the left edge of the wheel section, TC at its right edge (= widget right minus padding).
        float scale = 2f, sectionRight = WidgetRenderer.Measure(cfg).Width - 14;
        float sectionLeft = sectionRight - (150 + 2 * 24);
        int y = (int)(WidgetRenderer.Height / 2 * scale);
        var absPx = bmp.GetPixel((int)((sectionLeft + 7) * scale), y);
        var tcPx = bmp.GetPixel((int)((sectionRight - 7) * scale), y);
        Assert.Equal(abs, IsNear(absPx, SKColor.Parse(cfg.Colors.Abs)));
        Assert.Equal(tc, IsNear(tcPx, new SKColor(0x4D, 0xAB, 0xF7)));
    }

    private static bool IsNear(SKColor a, SKColor b) =>
        Math.Abs(a.Red - b.Red) < 25 && Math.Abs(a.Green - b.Green) < 25 && Math.Abs(a.Blue - b.Blue) < 25;

    [Fact]
    public void Layout_shrinks_when_parts_are_hidden()
    {
        var full = new WidgetConfig();
        var tracesOnly = new WidgetConfig { Bars = { Show = false }, Wheel = { Show = false }, Info = { Gear = false, Speed = false, AidLights = false } };
        Assert.True(WidgetRenderer.Measure(tracesOnly).Width < WidgetRenderer.Measure(full).Width);
        Assert.Equal(WidgetRenderer.Height, WidgetRenderer.Measure(tracesOnly).Height);
    }

    [Fact]
    public void Renders_edit_mode_and_status_without_data()
    {
        var cfg = new WidgetConfig();
        var size = WidgetRenderer.MeasurePixels(cfg, 1f);
        using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var r = new WidgetRenderer())
            r.Render(canvas, cfg, new InputHistory(16), 1f, new WidgetRenderer.RenderOptions(true, "EDITING VR POSITION", "Waiting for Le Mans Ultimate data", Hint));
        SaveArtifact(bmp, "widget-edit-nodata.png");
    }

    private const string Hint = "Num 8/2/4/6 move  ·  Num 9/3 distance  ·  Num 7/1 tilt  ·  Num / and * turn  ·  Num +/− size  ·  Num 5 reset  ·  hold Ctrl for fine steps  ·  Ctrl+Alt+E done";

    [Fact]
    public void Renders_edit_banner_on_a_narrow_widget()
    {
        var cfg = new WidgetConfig { Traces = { Show = false } };
        var size = WidgetRenderer.MeasurePixels(cfg, 2f);
        using var bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var r = new WidgetRenderer())
            r.Render(canvas, cfg, DemoHistory(), 2f, new WidgetRenderer.RenderOptions(true, "EDITING VR POSITION", null, Hint));
        SaveArtifact(bmp, "widget-edit-narrow.png");
    }

    /// <summary>Writes renders next to the test binaries for visual inspection.</summary>
    private static void SaveArtifact(SKBitmap bmp, string name)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "renders");
        Directory.CreateDirectory(dir);
        using var img = SKImage.FromBitmap(bmp);
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        using var fs = File.Create(Path.Combine(dir, name));
        data.SaveTo(fs);
    }
}
