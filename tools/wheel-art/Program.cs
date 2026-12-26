// Renders the generic wheel pictures used by the widget (src/PedalOverlay.Render/Assets/Wheels/generic-*.png).
// They're drawn rather than photographed so they can ship with the repo under its own license.
// Usage: dotnet run --project tools/wheel-art -- <output dir> [preview background hex]
using SkiaSharp;

const int Work = 1024, Out = 512;
string outDir = args.Length > 0 ? args[0] : ".";
Directory.CreateDirectory(outDir);
Art.Save(Path.Combine(outDir, "generic-round.png"), Art.Round, Work, Out);
Art.Save(Path.Combine(outDir, "generic-formula.png"), Art.Formula, Work, Out);
if (args.Length > 1 && args[1] == "--preview") Art.Preview(outDir);
Console.WriteLine($"Wrote generic-round.png and generic-formula.png to {Path.GetFullPath(outDir)}");

static class Art
{
    // Canvas units: the origin is the wheel's center and ±512 is the picture's edge.
    public static void Save(string path, Action<SKCanvas> draw, int work, int size)
    {
        var info = new SKImageInfo(work, work, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        c.Translate(work / 2f, work / 2f);
        c.Scale(work / 1024f);
        draw(c);
        using var full = surface.Snapshot();

        using var small = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        small.Canvas.Clear(SKColors.Transparent);
        small.Canvas.DrawImage(full, new SKRect(0, 0, size, size), new SKSamplingOptions(SKCubicResampler.Mitchell), null);
        using var image = small.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    /// <summary>Both pictures on the widget's dark background at full and widget size, for eyeballing.</summary>
    public static void Preview(string dir)
    {
        using var surface = SKSurface.Create(new SKImageInfo(1240, 560));
        var c = surface.Canvas;
        c.Clear(new SKColor(0x14, 0x14, 0x14));
        float x = 16;
        foreach (var name in new[] { "generic-round.png", "generic-formula.png" })
        {
            using var img = SKImage.FromEncodedData(Path.Combine(dir, name));
            var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
            c.DrawImage(img, SKRect.Create(x, 16, 512, 512), sampling, null);
            c.DrawImage(img, SKRect.Create(x + 520, 16, 96, 96), sampling, null);
            x += 620;
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "preview.png"), data.ToArray());
    }

    // ---------------------------------------------------------------- round, three-spoke GT wheel

    public static void Round(SKCanvas c)
    {
        const float ro = 498, ri = 408, mid = (ro + ri) / 2;

        // Spokes: brushed aluminium, side spokes slightly below the horizontal, lightening slots.
        using var spokes = SpokePath();
        Metal(c, spokes);

        // Hub: black anodized boss with a polished ring and six bolts, leather horn pad.
        Shadowed(c, p => c.DrawCircle(0, 18, 128, p), 8);
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(-30, -20), 170,
                   [new SKColor(0x34, 0x35, 0x38), new SKColor(0x12, 0x12, 0x14)], SKShaderTileMode.Clamp)))
            c.DrawCircle(0, 18, 128, p);
        PolishedRing(c, 0, 18, 128, 7);
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.PI * 2 * i / 6 + MathF.PI / 6;
            Bolt(c, MathF.Cos(a) * 104, 18 + MathF.Sin(a) * 104, 10);
        }
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(-20, -5), 110,
                   [new SKColor(0x2A, 0x2A, 0x2A), new SKColor(0x0C, 0x0C, 0x0C)], SKShaderTileMode.Clamp)))
            c.DrawCircle(0, 18, 76, p);
        Texture(c, p => c.DrawCircle(0, 18, 76, p), Leather(), 0.22f);
        using (var p = Stroke(new SKColor(0x5A, 0x5C, 0x60), 3))
            c.DrawCircle(0, 18, 44, p);
        using (var p = Stroke(new SKColor(0x8A, 0x8A, 0x8A, 0x90), 2.5f, dash: [7, 6]))
            c.DrawCircle(0, 18, 70, p);

        // Buttons on the side spokes.
        Button(c, -196, 4, 21, new SKColor(0x3B, 0x8B, 0xF6));
        Button(c, -196, 66, 21, new SKColor(0x2F, 0xC2, 0x5A));
        Button(c, 196, 4, 21, new SKColor(0xF0, 0x3E, 0x3E));
        Button(c, 196, 66, 21, new SKColor(0xF5, 0xB8, 0x1C));

        // Rim: a leather tube. Shading runs across the tube; a key light from the upper left.
        using var rim = Ring(ri, ro);
        Shadowed(c, p => c.DrawPath(rim, p), 10);
        using (var p = Fill(SKShader.CreateRadialGradient(SKPoint.Empty, ro,
                   [new SKColor(0x07, 0x07, 0x07), new SKColor(0x1D, 0x1D, 0x1E), new SKColor(0x2E, 0x2E, 0x30),
                    new SKColor(0x1A, 0x1A, 0x1B), new SKColor(0x06, 0x06, 0x06)],
                   [ri / ro, (ri + 22) / ro, (mid + 6) / ro, (ro - 18) / ro, 1f], SKShaderTileMode.Clamp)))
            c.DrawPath(rim, p);
        Texture(c, p => c.DrawPath(rim, p), Leather(), 0.30f);
        Light(c, p => c.DrawPath(rim, p));
        Specular(c, mid + 8, 12, 196, 82, 60);
        Specular(c, mid + 4, 8, 20, 50, 26);

        // Inner seam stitching.
        Stitches(c, ri + 9, new SKColor(0x8C, 0x8C, 0x8C, 0x70), skipFrom: 262, skipTo: 278);

        // 12 o'clock stripe, shaded like the rim.
        using var stripe = Ring(ri - 0.5f, ro + 0.5f, 266.5f, 7f);
        using (var p = Fill(new SKColor(0xF2, 0xC1, 0x1A)))
            c.DrawPath(stripe, p);
        using (var p = Fill(SKShader.CreateRadialGradient(SKPoint.Empty, ro,
                   [new SKColor(0x50, 0x50, 0x50), new SKColor(0xFF, 0xFF, 0xFF), new SKColor(0x46, 0x46, 0x46)],
                   [ri / ro, (mid + 6) / ro, 1f], SKShaderTileMode.Clamp)))
        {
            p.BlendMode = SKBlendMode.Multiply;
            c.DrawPath(stripe, p);
        }
        Texture(c, p => c.DrawPath(stripe, p), Leather(), 0.18f);
    }

    private static SKPath SpokePath()
    {
        var left = Poly((-90, -46), (-300, -56), (-470, -84), (-470, 122), (-300, 104), (-90, 92));
        var right = Mirror(left);
        var bottom = Poly((-58, 100), (-70, 300), (-96, 470), (96, 470), (70, 300), (58, 100));
        var hub = new SKPath();
        hub.AddCircle(0, 18, 150);

        var all = hub.Op(left, SKPathOp.Union)!.Op(right, SKPathOp.Union)!.Op(bottom, SKPathOp.Union)!;
        using var holes = new SKPath();
        holes.AddRoundRect(new SKRoundRect(new SKRect(-392, -8, -286, 58), 32, 32));
        holes.AddRoundRect(new SKRoundRect(new SKRect(286, -8, 392, 58), 32, 32));
        holes.AddRoundRect(new SKRoundRect(new SKRect(-30, 250, 30, 380), 30, 30));
        var result = all.Op(holes, SKPathOp.Difference)!;

        // Round the polygon corners.
        using var corner = SKPathEffect.CreateCorner(34);
        using var paint = new SKPaint { PathEffect = corner, Style = SKPaintStyle.Fill };
        var rounded = new SKPath();
        paint.GetFillPath(result, rounded);
        return rounded;
    }

    private static void Metal(SKCanvas c, SKPath path)
    {
        Shadowed(c, p => c.DrawPath(path, p), 9);
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(-420, -160), new SKPoint(380, 420),
                   [new SKColor(0xD9, 0xDC, 0xE0), new SKColor(0x9C, 0xA1, 0xA8), new SKColor(0xC9, 0xCD, 0xD2),
                    new SKColor(0x86, 0x8B, 0x92), new SKColor(0xB4, 0xB8, 0xBE)],
                   [0f, 0.3f, 0.5f, 0.75f, 1f], SKShaderTileMode.Clamp)))
            c.DrawPath(path, p);
        // Brushing: stretched turbulence, overlaid.
        Texture(c, p => c.DrawPath(path, p), SKShader.CreatePerlinNoiseTurbulence(0.002f, 0.55f, 3, 7), 0.35f);
        // Chamfered edges: light on the upper left, dark on the lower right.
        using (var p = Stroke(SKShader.CreateLinearGradient(new SKPoint(-300, -300), new SKPoint(300, 300),
                   [new SKColor(0xFF, 0xFF, 0xFF, 0xE0), new SKColor(0x40, 0x44, 0x4A, 0xF0)], SKShaderTileMode.Clamp), 5))
            c.DrawPath(path, p);
        using (var p = Stroke(new SKColor(0x2A, 0x2D, 0x32, 0xC0), 1.6f))
            c.DrawPath(path, p);
    }

    // ---------------------------------------------------------------- formula wheel

    public static void Formula(SKCanvas c)
    {
        // Paddles behind the body, visible through the hand openings.
        foreach (int side in new[] { -1, 1 })
        {
            using var paddle = Poly((side * 300, -150), (side * 470, -128), (side * 482, -30), (side * 470, 90), (side * 300, 110));
            using var rp = Rounded(paddle, 30);
            using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(0, -150), new SKPoint(0, 110),
                       [new SKColor(0x3A, 0x3C, 0x40), new SKColor(0x15, 0x16, 0x18)], SKShaderTileMode.Clamp)))
                c.DrawPath(rp, p);
            Texture(c, p => c.DrawPath(rp, p), CarbonShader(0.7f), 0.55f);
            using (var p = Stroke(new SKColor(0x6A, 0x6E, 0x74, 0xA0), 2))
                c.DrawPath(rp, p);
        }

        // Grips: rubberised alcantara, shaded as cylinders.
        foreach (int side in new[] { -1, 1 })
        {
            using var grip = GripPath(side);
            Shadowed(c, p => c.DrawPath(grip, p), 10);
            float x0 = side * 500, x1 = side * 385;
            using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(x0, 0), new SKPoint(x1, 0),
                       [new SKColor(0x06, 0x06, 0x06), new SKColor(0x2C, 0x2C, 0x2E), new SKColor(0x3A, 0x3A, 0x3C),
                        new SKColor(0x18, 0x18, 0x19), new SKColor(0x05, 0x05, 0x05)],
                       [0f, 0.25f, 0.45f, 0.8f, 1f], SKShaderTileMode.Clamp)))
                c.DrawPath(grip, p);
            Texture(c, p => c.DrawPath(grip, p), Alcantara(), 0.35f);
            Light(c, p => c.DrawPath(grip, p));
            // Soft highlight running down the grip.
            using (var p = Stroke(SKColors.White.WithAlpha(40), 16))
            {
                p.StrokeCap = SKStrokeCap.Round;
                p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9);
                c.DrawLine(side * 462, -150, side * 458, 200, p);
            }
        }

        // Carbon body.
        using var body = BodyPath();
        Shadowed(c, p => c.DrawPath(body, p), 12);
        using (var p = Fill(new SKColor(0x16, 0x17, 0x19)))
            c.DrawPath(body, p);
        Texture(c, p => c.DrawPath(body, p), CarbonShader(1f), 1f, SKBlendMode.SrcOver);
        // Clear-coat gloss: a broad diagonal sheen.
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(-300, -300), new SKPoint(200, 260),
                   [SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(34), SKColors.White.WithAlpha(0), SKColors.White.WithAlpha(12), SKColors.White.WithAlpha(0)],
                   [0f, 0.32f, 0.5f, 0.78f, 1f], SKShaderTileMode.Clamp)))
            c.DrawPath(body, p);
        using (var p = Stroke(SKShader.CreateLinearGradient(new SKPoint(0, -290), new SKPoint(0, 320),
                   [new SKColor(0x9A, 0x9E, 0xA6, 0xD0), new SKColor(0x30, 0x32, 0x36, 0xD0)], SKShaderTileMode.Clamp), 4))
            c.DrawPath(body, p);

        // Shift lights.
        var housing = new SKRoundRect(new SKRect(-232, -252, 232, -216), 10, 10);
        using (var p = Fill(new SKColor(0x05, 0x05, 0x06)))
            c.DrawRoundRect(housing, p);
        using (var p = Stroke(new SKColor(0x55, 0x58, 0x5E), 2))
            c.DrawRoundRect(housing, p);
        SKColor green = new(0x3C, 0xE0, 0x5A), red = new(0xFF, 0x3B, 0x30), blue = new(0x3D, 0x8B, 0xFF);
        for (int i = 0; i < 15; i++)
        {
            var col = i < 5 ? green : i < 10 ? red : blue;
            float x = -210 + i * 30;
            Led(c, new SKRect(x - 10, -240, x + 10, -228), col);
        }

        // Display.
        var bezel = new SKRoundRect(new SKRect(-138, -200, 138, -36), 16, 16);
        using (var p = Fill(new SKColor(0x04, 0x04, 0x05)))
            c.DrawRoundRect(bezel, p);
        using (var p = Stroke(new SKColor(0x60, 0x64, 0x6B), 2.5f))
            c.DrawRoundRect(bezel, p);
        var screen = new SKRoundRect(new SKRect(-124, -188, 124, -48), 8, 8);
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(0, -188), new SKPoint(0, -48),
                   [new SKColor(0x0F, 0x16, 0x20), new SKColor(0x06, 0x09, 0x0E)], SKShaderTileMode.Clamp)))
            c.DrawRoundRect(screen, p);
        DisplayContent(c);
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(-124, -188), new SKPoint(40, -48),
                   [SKColors.White.WithAlpha(30), SKColors.White.WithAlpha(0)], SKShaderTileMode.Clamp)))
        {
            c.Save();
            c.ClipRoundRect(screen, antialias: true);
            using var glare = Poly((-124, -188), (60, -188), (-30, -48), (-124, -48));
            c.DrawPath(glare, p);
            c.Restore();
        }

        // Controls.
        Button(c, -388, -206, 21, new SKColor(0x3B, 0x8B, 0xF6));
        Button(c, 388, -206, 21, new SKColor(0xF0, 0x3E, 0x3E));
        Button(c, -206, -158, 20, new SKColor(0x2F, 0xC2, 0x5A));
        Button(c, 206, -158, 20, new SKColor(0xF5, 0xB8, 0x1C));
        Encoder(c, -206, -76, 30, new SKColor(0xFF, 0x8A, 0x1E));
        Encoder(c, 206, -76, 30, new SKColor(0x2E, 0xC4, 0xF0));
        Button(c, -278, 6, 20, new SKColor(0xE8, 0xE8, 0xE8));
        Button(c, 278, 6, 20, new SKColor(0xA8, 0x5C, 0xFF));
        Button(c, -278, 82, 20, new SKColor(0x2F, 0xC2, 0x5A));
        Button(c, 278, 82, 20, new SKColor(0x3B, 0x8B, 0xF6));
        Encoder(c, -150, 92, 44, new SKColor(0x2F, 0xC2, 0x5A));
        Encoder(c, 150, 92, 44, new SKColor(0xF0, 0x3E, 0x3E));
        Encoder(c, -150, 2, 26, null);
        Encoder(c, 150, 2, 26, null);
        Button(c, -58, 206, 19, new SKColor(0xF5, 0xB8, 0x1C));
        Button(c, 58, 206, 19, new SKColor(0xE8, 0xE8, 0xE8));
        // Center emblem plate (blank).
        var plate = new SKRoundRect(new SKRect(-48, 110, 48, 150), 8, 8);
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(0, 110), new SKPoint(0, 150),
                   [new SKColor(0xC8, 0xCC, 0xD2), new SKColor(0x70, 0x75, 0x7C)], SKShaderTileMode.Clamp)))
            c.DrawRoundRect(plate, p);
        using (var p = Fill(new SKColor(0x18, 0x19, 0x1B)))
            c.DrawRoundRect(new SKRoundRect(new SKRect(-42, 116, 42, 144), 5, 5), p);
        for (int i = 0; i < 4; i++)
            Bolt(c, i < 2 ? -330 + i * 660 : -330 + (i - 2) * 660, i < 2 ? -170 : 186, 8);
    }

    private static SKPath GripPath(int side)
    {
        var p = new SKPath();
        float s = side;
        p.MoveTo(s * 400, -268);
        p.CubicTo(s * 470, -272, s * 502, -205, s * 500, -120);
        p.LineTo(s * 496, 190);
        p.CubicTo(s * 494, 268, s * 446, 306, s * 402, 302);
        p.CubicTo(s * 372, 299, s * 380, 262, s * 384, 205);
        p.LineTo(s * 388, -150);
        p.CubicTo(s * 390, -225, s * 380, -264, s * 400, -268);
        p.Close();
        return p;
    }

    private static SKPath BodyPath()
    {
        var p = new SKPath();
        p.MoveTo(-438, -252);
        p.CubicTo(-220, -292, 220, -292, 438, -252);
        p.LineTo(446, -186);
        p.LineTo(392, -162);
        p.LineTo(322, -118);
        p.LineTo(322, 146);
        p.LineTo(392, 184);
        p.LineTo(446, 196);
        p.LineTo(446, 252);
        p.LineTo(300, 262);
        p.LineTo(162, 268);
        p.LineTo(96, 322);
        p.LineTo(-96, 322);
        p.LineTo(-162, 268);
        p.LineTo(-300, 262);
        p.LineTo(-446, 252);
        p.LineTo(-446, 196);
        p.LineTo(-392, 184);
        p.LineTo(-322, 146);
        p.LineTo(-322, -118);
        p.LineTo(-392, -162);
        p.LineTo(-446, -186);
        p.Close();
        return Rounded(p, 30);
    }

    private static void DisplayContent(SKCanvas c)
    {
        using var tf = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        using var small = new SKFont(tf, 20);
        using var white = Fill(new SKColor(0xF2, 0xF4, 0xF7));
        using var grey = Fill(new SKColor(0x8A, 0x93, 0xA0));
        using var green = Fill(new SKColor(0x3C, 0xE0, 0x5A));
        // No big gear digit: the widget draws the live gear over the wheel's center.
        for (int i = 0; i < 12; i++)
        {
            float x = -108 + i * 18.4f;
            using var seg = Fill(i < 8 ? new SKColor(0x3C, 0xE0, 0x5A) : i < 10 ? new SKColor(0xF5, 0xB8, 0x1C) : new SKColor(0x2A, 0x30, 0x38));
            c.DrawRoundRect(new SKRect(x, -146, x + 14, -132), 2, 2, seg);
        }
        c.DrawText("P3", -112, -100, SKTextAlign.Left, small, white);
        c.DrawText("L 12/30", 112, -100, SKTextAlign.Right, small, white);
        c.DrawText("1:32.48", -112, -162, SKTextAlign.Left, small, grey);
        c.DrawText("-0.21", 112, -162, SKTextAlign.Right, small, green);
        c.DrawText("TC 3", -112, -62, SKTextAlign.Left, small, grey);
        c.DrawText("BB 56", 112, -62, SKTextAlign.Right, small, grey);
    }

    // ---------------------------------------------------------------- parts

    private static void Button(SKCanvas c, float x, float y, float r, SKColor led)
    {
        Shadowed(c, p => c.DrawCircle(x, y, r * 1.22f, p), 5);
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(x - r * 0.4f, y - r * 0.5f), r * 1.6f,
                   [new SKColor(0x4A, 0x4C, 0x50), new SKColor(0x0E, 0x0E, 0x10)], SKShaderTileMode.Clamp)))
            c.DrawCircle(x, y, r * 1.22f, p);
        // Lit ring with a soft glow.
        using (var glow = Stroke(led.WithAlpha(150), r * 0.34f))
        {
            glow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.22f);
            c.DrawCircle(x, y, r * 0.93f, glow);
        }
        using (var ring = Stroke(led, r * 0.17f))
            c.DrawCircle(x, y, r * 0.93f, ring);
        // Cap.
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(x - r * 0.3f, y - r * 0.35f), r,
                   [new SKColor(0x3A, 0x3B, 0x3E), new SKColor(0x09, 0x09, 0x0A)], SKShaderTileMode.Clamp)))
            c.DrawCircle(x, y, r * 0.74f, p);
        using (var p = Fill(SKColors.White.WithAlpha(60)))
        {
            p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.08f);
            c.DrawOval(new SKRect(x - r * 0.45f, y - r * 0.58f, x + r * 0.15f, y - r * 0.28f), p);
        }
    }

    private static void Encoder(SKCanvas c, float x, float y, float r, SKColor? led)
    {
        Shadowed(c, p => c.DrawCircle(x, y, r, p), 6);
        // Machined aluminium: a sweep gradient reads as radial brushing.
        using (var p = Fill(SKShader.CreateSweepGradient(new SKPoint(x, y),
                   [new SKColor(0x8A, 0x8E, 0x94), new SKColor(0xF0, 0xF2, 0xF4), new SKColor(0x70, 0x74, 0x7A), new SKColor(0xD8, 0xDB, 0xDF),
                    new SKColor(0x66, 0x6A, 0x70), new SKColor(0xE6, 0xE8, 0xEB), new SKColor(0x8A, 0x8E, 0x94)])))
            c.DrawCircle(x, y, r, p);
        // Knurling.
        using (var p = Stroke(new SKColor(0x20, 0x22, 0x25, 0xB0), Math.Max(1.4f, r * 0.045f)))
            for (int i = 0; i < 40; i++)
            {
                float a = MathF.PI * 2 * i / 40;
                float cs = MathF.Cos(a), sn = MathF.Sin(a);
                c.DrawLine(x + cs * r * 0.82f, y + sn * r * 0.82f, x + cs * r * 0.98f, y + sn * r * 0.98f, p);
            }
        using (var p = Stroke(new SKColor(0x30, 0x32, 0x36), 1.5f))
            c.DrawCircle(x, y, r, p);
        // Cap.
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(x - r * 0.25f, y - r * 0.3f), r,
                   [new SKColor(0x3C, 0x3E, 0x42), new SKColor(0x0C, 0x0C, 0x0E)], SKShaderTileMode.Clamp)))
            c.DrawCircle(x, y, r * 0.7f, p);
        if (led is { } col)
        {
            using var glow = Stroke(col.WithAlpha(150), r * 0.14f);
            glow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.1f);
            c.DrawCircle(x, y, r * 0.58f, glow);
            using var ring = Stroke(col, r * 0.07f);
            c.DrawCircle(x, y, r * 0.58f, ring);
        }
        using (var p = Stroke(new SKColor(0xF0, 0xF0, 0xF0), Math.Max(2, r * 0.08f)))
        {
            p.StrokeCap = SKStrokeCap.Round;
            c.DrawLine(x, y - r * 0.18f, x, y - r * 0.48f, p);
        }
    }

    private static void Led(SKCanvas c, SKRect rect, SKColor col)
    {
        using (var glow = Fill(col.WithAlpha(170)))
        {
            glow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 7);
            c.DrawRoundRect(rect, 4, 4, glow);
        }
        using (var p = Fill(SKShader.CreateLinearGradient(new SKPoint(0, rect.Top), new SKPoint(0, rect.Bottom),
                   [Lighten(col, 0.55f), col], SKShaderTileMode.Clamp)))
            c.DrawRoundRect(rect, 3, 3, p);
    }

    private static void Bolt(SKCanvas c, float x, float y, float r)
    {
        using (var p = Fill(SKShader.CreateRadialGradient(new SKPoint(x - r * 0.4f, y - r * 0.4f), r * 1.6f,
                   [new SKColor(0xEE, 0xEF, 0xF1), new SKColor(0x6E, 0x72, 0x78)], SKShaderTileMode.Clamp)))
            c.DrawCircle(x, y, r, p);
        using var hex = new SKPath();
        for (int i = 0; i < 6; i++)
        {
            float a = MathF.PI * 2 * i / 6;
            float px = x + MathF.Cos(a) * r * 0.5f, py = y + MathF.Sin(a) * r * 0.5f;
            if (i == 0) hex.MoveTo(px, py); else hex.LineTo(px, py);
        }
        hex.Close();
        using (var p = Fill(new SKColor(0x26, 0x28, 0x2B)))
            c.DrawPath(hex, p);
    }

    private static void PolishedRing(SKCanvas c, float x, float y, float r, float w)
    {
        using var p = Stroke(SKShader.CreateSweepGradient(new SKPoint(x, y),
            [new SKColor(0x90, 0x94, 0x9A), new SKColor(0xF4, 0xF5, 0xF7), new SKColor(0x6C, 0x70, 0x76), new SKColor(0xE0, 0xE2, 0xE5),
             new SKColor(0x70, 0x74, 0x7A), new SKColor(0x90, 0x94, 0x9A)]), w);
        c.DrawCircle(x, y, r, p);
    }

    private static void Stitches(SKCanvas c, float r, SKColor col, float skipFrom, float skipTo)
    {
        using var p = Stroke(col, 1.8f);
        p.StrokeCap = SKStrokeCap.Round;
        for (float a = 0; a < 360; a += 2.1f)
        {
            if (a > skipFrom && a < skipTo) continue;
            float a0 = a * MathF.PI / 180, a1 = (a + 1.1f) * MathF.PI / 180;
            c.DrawLine(MathF.Cos(a0) * (r - 4), MathF.Sin(a0) * (r - 4), MathF.Cos(a1) * (r + 4), MathF.Sin(a1) * (r + 4), p);
        }
    }

    // ---------------------------------------------------------------- materials

    private static SKShader Leather() =>
        SKShader.CreateColorFilter(SKShader.CreatePerlinNoiseFractalNoise(0.09f, 0.09f, 4, 3), Gray());

    private static SKShader Alcantara() =>
        SKShader.CreateColorFilter(SKShader.CreatePerlinNoiseFractalNoise(0.6f, 0.6f, 2, 11), Gray());

    private static SKColorFilter Gray() => SKColorFilter.CreateColorMatrix(
    [
        1, 0, 0, 0, 0,
        1, 0, 0, 0, 0,
        1, 0, 0, 0, 0,
        0, 0, 0, 0, 1,
    ]);

    /// <summary>2x2 twill carbon weave, tiled and turned 45°.</summary>
    private static SKShader CarbonShader(float scale)
    {
        const int cell = 12, n = 4;
        var info = new SKImageInfo(cell * n, cell * n, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var c = surface.Canvas;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                bool horizontal = (i + j) % n < 2;
                var rect = SKRect.Create(i * cell, j * cell, cell, cell);
                var (a, b) = horizontal
                    ? (new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Left, rect.Bottom))
                    : (new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Top));
                SKColor[] cols = horizontal
                    ? [new SKColor(0x1A, 0x1B, 0x1D), new SKColor(0x3C, 0x3E, 0x42), new SKColor(0x1A, 0x1B, 0x1D)]
                    : [new SKColor(0x0E, 0x0E, 0x10), new SKColor(0x22, 0x23, 0x26), new SKColor(0x0E, 0x0E, 0x10)];
                using var p = Fill(SKShader.CreateLinearGradient(a, b, cols, SKShaderTileMode.Clamp));
                c.DrawRect(rect, p);
            }
        using var tile = surface.Snapshot();
        var m = SKMatrix.CreateScale(scale, scale).PostConcat(SKMatrix.CreateRotationDegrees(45));
        return SKShader.CreateImage(tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat,
            new SKSamplingOptions(SKFilterMode.Linear), m);
    }

    private static void Texture(SKCanvas c, Action<SKPaint> draw, SKShader shader, float alpha, SKBlendMode mode = SKBlendMode.Overlay)
    {
        using var p = Fill(shader);
        p.BlendMode = mode;
        p.Color = SKColors.White.WithAlpha((byte)(alpha * 255));
        draw(p);
    }

    /// <summary>Key light from the upper left.</summary>
    private static void Light(SKCanvas c, Action<SKPaint> draw)
    {
        using var p = Fill(SKShader.CreateLinearGradient(new SKPoint(-420, -420), new SKPoint(420, 420),
            [SKColors.White.WithAlpha(46), SKColors.White.WithAlpha(0), SKColors.Black.WithAlpha(70)],
            [0f, 0.5f, 1f], SKShaderTileMode.Clamp));
        draw(p);
    }

    private static void Specular(SKCanvas c, float r, float width, float start, float sweep, byte alpha)
    {
        using var p = Stroke(SKColors.White.WithAlpha(alpha), width);
        p.StrokeCap = SKStrokeCap.Round;
        p.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, width * 0.6f);
        using var path = new SKPath();
        path.AddArc(new SKRect(-r, -r, r, r), start, sweep);
        c.DrawPath(path, p);
    }

    private static void Shadowed(SKCanvas c, Action<SKPaint> draw, float sigma)
    {
        using var p = Fill(SKColors.Black.WithAlpha(150));
        p.ImageFilter = SKImageFilter.CreateDropShadowOnly(sigma * 0.3f, sigma * 0.6f, sigma, sigma, SKColors.Black.WithAlpha(170));
        draw(p);
    }

    // ---------------------------------------------------------------- geometry & paint helpers

    private static SKPath Ring(float ri, float ro, float start = 0, float sweep = 360)
    {
        var p = new SKPath();
        if (sweep >= 360)
        {
            p.AddCircle(0, 0, ro);
            p.AddCircle(0, 0, ri, SKPathDirection.CounterClockwise);
            return p;
        }
        p.ArcTo(new SKRect(-ro, -ro, ro, ro), start, sweep, true);
        p.ArcTo(new SKRect(-ri, -ri, ri, ri), start + sweep, -sweep, false);
        p.Close();
        return p;
    }

    private static SKPath Poly(params (float X, float Y)[] pts)
    {
        var p = new SKPath();
        p.MoveTo(pts[0].X, pts[0].Y);
        foreach (var (x, y) in pts.Skip(1)) p.LineTo(x, y);
        p.Close();
        return p;
    }

    private static SKPath Mirror(SKPath src)
    {
        var p = new SKPath(src);
        p.Transform(SKMatrix.CreateScale(-1, 1));
        return p;
    }

    private static SKPath Rounded(SKPath src, float radius)
    {
        using var corner = SKPathEffect.CreateCorner(radius);
        using var paint = new SKPaint { PathEffect = corner, Style = SKPaintStyle.Fill };
        var dst = new SKPath();
        paint.GetFillPath(src, dst);
        return dst;
    }

    private static SKColor Lighten(SKColor c, float t) => new(
        (byte)(c.Red + (255 - c.Red) * t), (byte)(c.Green + (255 - c.Green) * t), (byte)(c.Blue + (255 - c.Blue) * t), c.Alpha);

    private static SKPaint Fill(SKColor color) => new() { IsAntialias = true, Style = SKPaintStyle.Fill, Color = color };

    private static SKPaint Fill(SKShader shader) => new() { IsAntialias = true, Style = SKPaintStyle.Fill, Shader = shader };

    private static SKPaint Stroke(SKColor color, float width, float[]? dash = null) => new()
    {
        IsAntialias = true, Style = SKPaintStyle.Stroke, Color = color, StrokeWidth = width,
        PathEffect = dash is null ? null : SKPathEffect.CreateDash(dash, 0),
    };

    private static SKPaint Stroke(SKShader shader, float width) => new()
        { IsAntialias = true, Style = SKPaintStyle.Stroke, Shader = shader, StrokeWidth = width };
}
