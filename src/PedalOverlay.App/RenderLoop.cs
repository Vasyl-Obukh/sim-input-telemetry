using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using PedalOverlay.Render;
using PedalOverlay.Telemetry;
using PedalOverlay.Telemetry.Sources;
using PedalOverlay.VR;
using SkiaSharp;

namespace PedalOverlay.App;

/// <summary>
/// Render thread: draws the widget for the VR overlay (at 2x for sharpness in the headset) and for the
/// desktop window/preview, at about 90 frames per second.
/// </summary>
public sealed class RenderLoop : IDisposable
{
    private const float VrScale = 2f;
    private const double FrameSeconds = 1.0 / 90;
    private const double DesktopFrameSeconds = 1.0 / 60;
    private const double IdleFrameSeconds = 0.25;

    private readonly InputHistory _history;
    private readonly ProfileManager _profiles;
    private readonly OverlayState _state;
    private readonly VrOverlayHost _vr;
    private readonly DesktopFrameSink _desktop;
    private readonly DesktopFrameSink _preview;
    private readonly InputHistory _demoHistory = new(8192);
    private double _demoFilledUntil = double.NegativeInfinity;
    private readonly TelemetryHub _hub;
    private readonly Thread _thread;
    private volatile bool _stop;

    private SKBitmap? _vrBitmap, _desktopBitmap, _previewBitmap;
    private double _lastDesktopFrame = double.NegativeInfinity, _lastPreviewFrame = double.NegativeInfinity;
    private double _lastDataTime = double.NaN, _lastFullFrame = double.NegativeInfinity;

    public RenderLoop(InputHistory history, ProfileManager profiles, OverlayState state, VrOverlayHost vr, DesktopFrameSink desktop, DesktopFrameSink preview, TelemetryHub hub)
    {
        _history = history;
        _profiles = profiles;
        _state = state;
        _vr = vr;
        _desktop = desktop;
        _preview = preview;
        _hub = hub;
        _thread = new Thread(Run) { IsBackground = true, Name = "Render" };
        _thread.Start();
    }

    /// <summary>Last VR status, readable from any thread.</summary>
    public string VrStatus { get; private set; } = "Starting.";
    public bool VrConnected => _state.VrConnected;

    private void Run()
    {
        using var renderer = new WidgetRenderer();
        double next = Clock.Now;
        while (!_stop)
        {
            try
            {
                Frame(renderer);
            }
            catch (Exception ex)
            {
                VrStatus = "Render error: " + ex.Message;
            }

            next += FrameSeconds;
            double wait = next - Clock.Now;
            if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
            else next = Clock.Now; // fell behind; don't try to catch up
        }
        _vrBitmap?.Dispose();
        _desktopBitmap?.Dispose();
        _previewBitmap?.Dispose();
        _vr.Dispose();
    }

    private void Frame(WidgetRenderer renderer)
    {
        var profile = _profiles.Active;
        var cfg = profile.Widget;

        _vr.Tick();
        _state.VrConnected = _vr.IsConnected;
        VrStatus = _vr.StatusText;

        // Nothing new to show: redraw only a few times per second (picks up settings changes and the
        // "no data" state) instead of burning CPU at full rate while you sit in menus.
        double latestTime = _history.TryGetLatest(out var latest) ? latest.Time : -1;
        double now = Clock.Now;
        bool newData = latestTime != _lastDataTime;
        bool demoPreview = _preview.Wanted && _hub.Status.Game == GameId.None;
        if (!newData && !_state.EditMode && !demoPreview && now - _lastFullFrame < IdleFrameSeconds) return;
        _lastDataTime = latestTime;
        _lastFullFrame = now;

        string? status = StatusPill(_hub.Status);

        if (_vr.IsConnected)
        {
            bool editingVr = _state.EditMode && _state.EditTarget == EditTarget.Vr;
            var opts = new WidgetRenderer.RenderOptions(editingVr, "EDITING VR POSITION", status, _state.EditHint);
            var bmp = Ensure(ref _vrBitmap, WidgetRenderer.MeasurePixels(cfg, VrScale));
            using (var canvas = new SKCanvas(bmp)) renderer.Render(canvas, cfg, _history, VrScale, opts);
            _vr.Submit(bmp.GetPixels(), bmp.Width, bmp.Height, bmp.RowBytes, profile.Vr, _state.Visible);
        }

        if (_desktop.WantsFrame && Clock.Now - _lastDesktopFrame >= DesktopFrameSeconds - 0.002)
        {
            _lastDesktopFrame = Clock.Now;
            bool editingDesktop = _state.EditMode && _state.EditTarget == EditTarget.Desktop;
            var opts = new WidgetRenderer.RenderOptions(editingDesktop, "EDITING POSITION", status, _state.EditHint);
            float scale = profile.Desktop.Scale * _desktop.PixelScale;
            var bmp = Ensure(ref _desktopBitmap, WidgetRenderer.MeasurePixels(cfg, scale));
            using (var canvas = new SKCanvas(bmp)) renderer.Render(canvas, cfg, _history, scale, opts);
            _desktop.Publish(bmp);
        }

        if (_preview.WantsFrame && Clock.Now - _lastPreviewFrame >= DesktopFrameSeconds - 0.002)
        {
            _lastPreviewFrame = Clock.Now;
            // No game running: show the demo lap so settings changes can be seen.
            var history = demoPreview ? DemoHistory(now) : _history;
            var opts = new WidgetRenderer.RenderOptions(false, null, demoPreview ? null : status);
            var bmp = Ensure(ref _previewBitmap, WidgetRenderer.MeasurePixels(cfg, _preview.PixelScale));
            using (var canvas = new SKCanvas(bmp)) renderer.Render(canvas, cfg, history, _preview.PixelScale, opts);
            _preview.Publish(bmp);
        }
    }

    /// <summary>Tops up the preview's demo history to <paramref name="now"/> at 250 Hz.</summary>
    private InputHistory DemoHistory(double now)
    {
        const double step = 1.0 / 250;
        double t = Math.Max(_demoFilledUntil + step, now - 30);
        var f = new InputFrame();
        for (; t <= now; t += step)
        {
            DemoSource.Sample(t, ref f);
            f.Time = t;
            _demoHistory.Add(f);
            _demoFilledUntil = t;
        }
        return _demoHistory;
    }

    /// <summary>Short text drawn on the widget while no live data is coming in.</summary>
    private static string? StatusPill(HubStatus s) => s.Status switch
    {
        SourceStatus.Live => null,
        _ when s.Game != GameId.None => $"Waiting for {Games.NameOf(s.Game)} data",
        _ => "No game detected",
    };

    private static SKBitmap Ensure(ref SKBitmap? bmp, SKSizeI size)
    {
        if (bmp is null || bmp.Width != size.Width || bmp.Height != size.Height)
        {
            bmp?.Dispose();
            bmp = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        }
        return bmp;
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(2000);
    }
}
