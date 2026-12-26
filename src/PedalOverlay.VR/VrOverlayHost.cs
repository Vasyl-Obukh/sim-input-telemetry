using System.Diagnostics;
using System.Runtime.InteropServices;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using Valve.VR;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace PedalOverlay.VR;

public enum VrState
{
    /// <summary>SteamVR isn't running. We don't start it ourselves.</summary>
    SteamVrNotRunning,
    Connected,
    Error,
}

/// <summary>
/// A SteamVR overlay that shows the widget in the headset on top of any game. It attaches to the seated
/// tracking space, so it stays put in the cockpit and follows SteamVR recentering.
/// All methods must be called from the same (render) thread.
/// </summary>
public sealed class VrOverlayHost : IDisposable
{
    public const string AppKey = "pedaloverlay.app";
    private const string OverlayKey = "pedaloverlay.widget";
    private const double RetrySeconds = 3;

    private double _nextConnectAttempt = double.NegativeInfinity;
    private ulong _overlay;
    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private ID3D11Texture2D? _texture;
    private int _texWidth, _texHeight;
    private bool _visible;
    private readonly uint _eventSize = (uint)Marshal.SizeOf<VREvent_t>();

    public VrState State { get; private set; } = VrState.SteamVrNotRunning;
    public string StatusText { get; private set; } = "SteamVR is not running.";
    public bool IsConnected => State == VrState.Connected;

    private volatile bool _autoLaunchRequested;
    private volatile bool _autoLaunchDirty;

    /// <summary>Start with SteamVR. Can be set from any thread; applied on the render thread while connected.</summary>
    public bool AutoLaunchRequested
    {
        get => _autoLaunchRequested;
        set { _autoLaunchRequested = value; _autoLaunchDirty = true; }
    }
    public string? ManifestPath { get; set; }

    /// <summary>Connects when SteamVR appears and handles SteamVR events. Call every frame.</summary>
    public void Tick()
    {
        if (State != VrState.Connected)
        {
            double now = Clock.Now;
            if (now < _nextConnectAttempt) return;
            _nextConnectAttempt = now + RetrySeconds;
            TryConnect();
            return;
        }

        if (_autoLaunchDirty)
        {
            _autoLaunchDirty = false;
            ApplyAutoLaunch();
        }

        var ev = new VREvent_t();
        while (OpenVR.System?.PollNextEvent(ref ev, _eventSize) == true)
        {
            if (ev.eventType == (uint)EVREventType.VREvent_Quit)
            {
                OpenVR.System.AcknowledgeQuit_Exiting();
                Disconnect("SteamVR closed.");
                return;
            }
        }
    }

    private void TryConnect()
    {
        // Init with the overlay app type would launch SteamVR if it isn't running; only connect to a running one.
        if (!IsSteamVrRunning())
        {
            State = VrState.SteamVrNotRunning;
            StatusText = "SteamVR is not running.";
            return;
        }

        var err = EVRInitError.None;
        OpenVR.Init(ref err, EVRApplicationType.VRApplication_Overlay);
        if (err != EVRInitError.None)
        {
            State = VrState.Error;
            StatusText = $"SteamVR init failed: {err}.";
            OpenVR.Shutdown();
            return;
        }

        try
        {
            CreateDevice();

            var overlay = OpenVR.Overlay;
            // A stale handle can survive if a previous instance crashed; reuse it if so.
            var findErr = overlay.FindOverlay(OverlayKey, ref _overlay);
            if (findErr != EVROverlayError.None)
            {
                var createErr = overlay.CreateOverlay(OverlayKey, "Pedal Overlay", ref _overlay);
                if (createErr != EVROverlayError.None) throw new InvalidOperationException($"CreateOverlay failed: {createErr}");
            }
            overlay.SetOverlayFlag(_overlay, VROverlayFlags.IsPremultiplied, true);
            overlay.SetOverlayTextureColorSpace(_overlay, EColorSpace.Gamma);
            _visible = false;

            _autoLaunchDirty = false;
            ApplyAutoLaunch();

            State = VrState.Connected;
            StatusText = "Connected to SteamVR.";
        }
        catch (Exception ex)
        {
            Disconnect($"VR overlay setup failed: {ex.Message}");
            State = VrState.Error;
        }
    }

    private void ApplyAutoLaunch()
    {
        var apps = OpenVR.Applications;
        if (apps is null || ManifestPath is null) return;
        try
        {
            if (AutoLaunchRequested)
            {
                apps.AddApplicationManifest(ManifestPath, false);
                apps.SetApplicationAutoLaunch(AppKey, true);
            }
            else if (apps.IsApplicationInstalled(AppKey))
            {
                apps.SetApplicationAutoLaunch(AppKey, false);
            }
            if (apps.IsApplicationInstalled(AppKey))
                apps.IdentifyApplication((uint)Environment.ProcessId, AppKey);
        }
        catch (Exception)
        {
            // Auto-launch is a convenience; never fail the overlay because of it.
        }
    }

    private void CreateDevice()
    {
        // Use the GPU the headset is attached to.
        int adapterIndex = -1;
        OpenVR.System.GetDXGIOutputInfo(ref adapterIndex);

        IDXGIAdapter1? adapter = null;
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        if (adapterIndex >= 0 && factory.EnumAdapters1((uint)adapterIndex, out var a).Success) adapter = a;

        var levels = new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 };
        var hr = D3D11.D3D11CreateDevice(adapter, adapter is null ? DriverType.Hardware : DriverType.Unknown,
            DeviceCreationFlags.BgraSupport, levels, out _device, out _context);
        adapter?.Dispose();
        if (hr.Failure || _device is null) throw new InvalidOperationException($"D3D11CreateDevice failed: {hr}");
    }

    /// <summary>
    /// Uploads a premultiplied BGRA frame and positions the overlay. <paramref name="pixels"/> must stay valid for the call.
    /// </summary>
    public void Submit(IntPtr pixels, int width, int height, int rowBytes, VrPlacement placement, bool visible)
    {
        if (!IsConnected || _device is null || _context is null) return;
        var overlay = OpenVR.Overlay;

        bool show = visible && placement.Enabled;
        if (!show)
        {
            if (_visible) { overlay.HideOverlay(_overlay); _visible = false; }
            return;
        }

        if (_texture is null || width != _texWidth || height != _texHeight)
        {
            _texture?.Dispose();
            _texture = _device.CreateTexture2D(Format.B8G8R8A8_UNorm, (uint)width, (uint)height, 1, 1, null,
                BindFlags.ShaderResource, ResourceOptionFlags.None, ResourceUsage.Default, CpuAccessFlags.None);
            _texWidth = width;
            _texHeight = height;
        }

        _context.UpdateSubresource(_texture, 0, null, pixels, (uint)rowBytes, 0);
        _context.Flush();

        var tex = new Texture_t { handle = _texture.NativePointer, eType = ETextureType.DirectX, eColorSpace = EColorSpace.Gamma };
        var err = overlay.SetOverlayTexture(_overlay, ref tex);
        if (err != EVROverlayError.None)
        {
            StatusText = $"SetOverlayTexture failed: {err}.";
            return;
        }

        var m = PlacementEditor.ToMatrix34(placement);
        var pose = new HmdMatrix34_t
        {
            m0 = m[0], m1 = m[1], m2 = m[2], m3 = m[3],
            m4 = m[4], m5 = m[5], m6 = m[6], m7 = m[7],
            m8 = m[8], m9 = m[9], m10 = m[10], m11 = m[11],
        };
        overlay.SetOverlayTransformAbsolute(_overlay, ETrackingUniverseOrigin.TrackingUniverseSeated, ref pose);
        overlay.SetOverlayWidthInMeters(_overlay, placement.WidthMeters);
        overlay.SetOverlayAlpha(_overlay, placement.Opacity);

        if (!_visible)
        {
            overlay.ShowOverlay(_overlay);
            _visible = true;
        }
    }

    private static bool IsSteamVrRunning()
    {
        var procs = Process.GetProcessesByName("vrserver");
        foreach (var p in procs) p.Dispose();
        return procs.Length > 0;
    }

    private void Disconnect(string reason)
    {
        try
        {
            if (_overlay != 0) OpenVR.Overlay?.DestroyOverlay(_overlay);
        }
        catch (Exception) { }
        _overlay = 0;
        _visible = false;
        _texture?.Dispose();
        _texture = null;
        _texWidth = _texHeight = 0;
        _context?.Dispose();
        _context = null;
        _device?.Dispose();
        _device = null;
        try { OpenVR.Shutdown(); } catch (Exception) { }
        State = VrState.SteamVrNotRunning;
        StatusText = reason;
    }

    public void Dispose() => Disconnect("Stopped.");
}
