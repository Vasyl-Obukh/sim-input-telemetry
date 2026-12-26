using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wpf.Ui.Controls;
using Drawing = System.Drawing;
using MenuItem = System.Windows.Controls.MenuItem;
using WinForms = System.Windows.Forms;

namespace PedalOverlay.App;

/// <summary>
/// Notification-area icon. The icon itself is a WinForms NotifyIcon (reliable without a main window); its menu
/// is a WPF ContextMenu so it picks up the app's Fluent theme.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;
    private readonly ContextMenu _menu;
    private readonly MenuItem _edit, _visible, _profiles, _update;
    private readonly Separator _updateSeparator = new() { Visibility = Visibility.Collapsed };
    private readonly Func<IReadOnlyList<(string Name, bool Active, Action Activate)>> _listProfiles;
    private Window? _anchor;

    public event Action? OpenSettings, ToggleEdit, ToggleVisible, Exit, RestartToUpdate;

    public TrayIcon(Func<IReadOnlyList<(string Name, bool Active, Action Activate)>> listProfiles)
    {
        _listProfiles = listProfiles;
        _image = CreateIcon();

        _edit = Item("Edit placement", SymbolRegular.ArrowMove24, () => ToggleEdit?.Invoke());
        _visible = Item("Hide widget", SymbolRegular.EyeOff24, () => ToggleVisible?.Invoke());
        _profiles = new MenuItem { Header = "Profile", Icon = new SymbolIcon(SymbolRegular.Person24) };
        _update = Item("Restart to update", SymbolRegular.ArrowSync24, () => RestartToUpdate?.Invoke());
        _update.Visibility = Visibility.Collapsed;
        _menu = new ContextMenu();
        _menu.Items.Add(Item("Open settings", SymbolRegular.Settings24, () => OpenSettings?.Invoke()));
        _menu.Items.Add(_edit);
        _menu.Items.Add(_visible);
        _menu.Items.Add(_profiles);
        _menu.Items.Add(_updateSeparator);
        _menu.Items.Add(_update);
        _menu.Items.Add(new Separator());
        _menu.Items.Add(Item("Exit", SymbolRegular.Power24, () => Exit?.Invoke()));
        _menu.Closed += (_, _) => _anchor?.Hide();

        _icon = new WinForms.NotifyIcon { Icon = _image, Text = "Pedal Overlay", Visible = true };
        _icon.DoubleClick += (_, _) => OpenSettings?.Invoke();
        _icon.BalloonTipClicked += (_, _) => OpenSettings?.Invoke();
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Right) ShowMenu();
        };
    }

    public void Update(bool edit, bool visible, string tooltip, string toggleEditKeys, string toggleVisibleKeys)
    {
        _edit.Header = edit ? "Done editing" : "Edit placement";
        _edit.InputGestureText = toggleEditKeys;
        _visible.Header = visible ? "Hide widget" : "Show widget";
        _visible.Icon = new SymbolIcon(visible ? SymbolRegular.EyeOff24 : SymbolRegular.Eye24);
        _visible.InputGestureText = toggleVisibleKeys;
        // NotifyIcon tooltips are limited to 127 characters.
        _icon.Text = tooltip.Length > 127 ? tooltip[..127] : tooltip;
    }

    /// <summary>Shows "Restart to update to …" in the menu once a new version is downloaded.</summary>
    public void SetUpdateReady(string version)
    {
        _update.Header = $"Restart to update to {version}";
        _update.Visibility = Visibility.Visible;
        _updateSeparator.Visibility = Visibility.Visible;
    }

    public void Notify(string title, string text) =>
        _icon.ShowBalloonTip(8000, title, text, WinForms.ToolTipIcon.Info);

    private void ShowMenu()
    {
        _profiles.Items.Clear();
        foreach (var (name, active, activate) in _listProfiles())
        {
            var item = new MenuItem { Header = name, IsCheckable = true, IsChecked = active };
            item.Click += (_, _) => activate();
            _profiles.Items.Add(item);
        }

        // The menu needs a foreground window of ours, or it won't close when clicking elsewhere.
        _anchor ??= new Window
        {
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Width = 1,
            Height = 1,
            Left = -32000,
            Top = -32000,
            Topmost = true,
        };
        _anchor.Show();
        _anchor.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(_anchor).Handle);
        _menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }

    private static MenuItem Item(string header, SymbolRegular icon, Action click)
    {
        var item = new MenuItem { Header = header, Icon = new SymbolIcon(icon) };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Converts the app icon to a GDI icon for the notification area.</summary>
    private static Drawing.Icon CreateIcon()
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(AppIcon.Render(32)));
        using var png = new MemoryStream();
        encoder.Save(png);
        png.Position = 0;
        using var bmp = new Drawing.Bitmap(png);
        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Drawing.Icon.FromHandle(h);
            return (Drawing.Icon)tmp.Clone();
        }
        finally
        {
            Native.DestroyIcon(h);
        }
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
        _anchor?.Close();
    }
}
