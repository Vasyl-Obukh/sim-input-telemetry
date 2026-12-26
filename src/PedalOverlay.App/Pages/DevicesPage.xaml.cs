using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PedalOverlay.Core;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.App.Pages;

public partial class DevicesPage : UserControl, IDisposable
{
    private readonly SettingsContext _ctx;
    private readonly List<AxisRow> _rows;
    private readonly DispatcherTimer _meters;
    private CancellationTokenSource? _detect;
    private bool _polling;

    public DevicesPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();

        _rows = Enum.GetValues<AxisRole>().Select(r => new AxisRow(ctx.Settings, r, Save)).ToList();
        AxisList.ItemsSource = _rows;
        InvertClutchList.ItemsSource = new[] { GameId.AssettoCorsa, GameId.AssettoCorsaCompetizione, GameId.AssettoCorsaEvo }
            .Select(g => new InvertClutchItem(ctx.Settings, g, () => OnSourceSettingChanged(this, new RoutedEventArgs())))
            .ToList();

        // Live axis meters while the page is on screen.
        _meters = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(66) };
        _meters.Tick += async (_, _) => await UpdateMetersAsync();
        IsVisibleChanged += (_, _) => { if (IsVisible) _meters.Start(); else _meters.Stop(); };
    }

    private void Save() => _ctx.Host.Store.SaveSettings(_ctx.Settings);

    private async Task UpdateMetersAsync()
    {
        if (_polling) return;
        _polling = true;
        try
        {
            var snapshot = await _ctx.Host.Hub.SnapshotAxesAsync();
            foreach (var row in _rows)
            {
                if (row.Binding is not { } b) { row.Level = 0; continue; }
                var dev = snapshot.FirstOrDefault(d => d.InstanceGuid == b.InstanceGuid);
                row.Level = dev is not null && dev.Values.TryGetValue(b.Axis, out int raw) ? b.Normalize(raw) : 0;
            }
        }
        catch (Exception)
        {
            // Devices can disappear mid-read; the next tick tries again.
        }
        finally
        {
            _polling = false;
        }
    }

    private void OnSourceSettingChanged(object sender, RoutedEventArgs e)
    {
        Save();
        _ctx.Host.Hub.InvalidateSources();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is AxisRow row) row.Binding = null;
    }

    private void OnCancelDetect(object sender, RoutedEventArgs e) => _detect?.Cancel();

    private async void OnDetect(object sender, RoutedEventArgs e)
    {
        if (_detect is not null || (sender as FrameworkElement)?.Tag is not AxisRow row) return;
        foreach (var r in _rows) r.Status = "";
        _detect = new CancellationTokenSource();
        var token = _detect.Token;
        row.IsDetecting = true;
        string prompt = row.Role == AxisRole.Steering
            ? "Turn the wheel left and right, then center it…"
            : $"Press the {row.Label.ToLowerInvariant()} all the way, then let it go…";
        try
        {
            row.Status = prompt;
            var baseline = (await _ctx.Host.Hub.SnapshotAxesAsync()).ToList();
            if (baseline.Count == 0)
            {
                row.Status = "No game controllers found. Check that your wheelbase and pedals are connected.";
                return;
            }

            var stats = new Dictionary<(Guid, JoystickAxis), (int Base, int Min, int Max, string Name)>();
            foreach (var d in baseline)
                foreach (var (axis, v) in d.Values)
                    stats[(d.InstanceGuid, axis)] = (v, v, v, d.DeviceName);

            var end = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < end)
            {
                await Task.Delay(30, token);
                foreach (var d in await _ctx.Host.Hub.SnapshotAxesAsync())
                    foreach (var (axis, v) in d.Values)
                        if (stats.TryGetValue((d.InstanceGuid, axis), out var s))
                            stats[(d.InstanceGuid, axis)] = (s.Base, Math.Min(s.Min, v), Math.Max(s.Max, v), s.Name);
                int secs = (int)Math.Ceiling((end - DateTime.UtcNow).TotalSeconds);
                row.Status = $"{prompt} {secs}s";
            }

            var best = stats.OrderByDescending(kv => kv.Value.Max - kv.Value.Min).First();
            if (best.Value.Max - best.Value.Min < 6000)
            {
                row.Status = "No clear movement detected. Try again and move it through its full travel.";
                return;
            }

            var (guid, axisId) = best.Key;
            var st = best.Value;
            var binding = new DeviceAxisBinding { InstanceGuid = guid, DeviceName = st.Name, Axis = axisId };
            if (row.Role == AxisRole.Steering)
            {
                // Wheelbases report their whole rotation across the axis range, so map the full range rather
                // than how far the wheel was turned (which a game's soft lock or a short turn would cut down).
                bool standardRange = st.Min >= 0 && st.Max <= 65535;
                binding.RawMin = standardRange ? 0 : st.Min;
                binding.RawMax = standardRange ? 65535 : st.Max;
                binding.Deadzone = 0;
            }
            else
            {
                // Resting position is the baseline; fully pressed is whichever extreme is farther from it.
                binding.RawMin = st.Base;
                binding.RawMax = Math.Abs(st.Min - st.Base) > Math.Abs(st.Max - st.Base) ? st.Min : st.Max;
            }
            row.Status = "";
            row.Binding = binding;
        }
        catch (OperationCanceledException)
        {
            row.Status = "";
        }
        catch (Exception ex)
        {
            row.Status = "Detection failed: " + ex.Message;
        }
        finally
        {
            row.IsDetecting = false;
            _detect.Dispose();
            _detect = null;
        }
    }

    public void Dispose()
    {
        _meters.Stop();
        _detect?.Cancel();
    }
}
