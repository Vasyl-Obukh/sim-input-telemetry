using System.Windows;
using System.Windows.Controls;
using PedalOverlay.Core;

namespace PedalOverlay.App.Pages;

public partial class PlacementPage : UserControl, ISettingsPage
{
    private readonly SettingsContext _ctx;

    public PlacementPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();
        Refresh();
    }

    public void Refresh() => EditKeys.Keys = _ctx.Settings.Hotkeys.ToggleEdit;

    private void OnToggleEdit(object sender, RoutedEventArgs e)
    {
        _ctx.Host.ToggleEdit();
        _ctx.Refresh();
    }

    private void OnResetVr(object sender, RoutedEventArgs e) => PlacementEditor.Apply(_ctx.Selected.Vr, EditAction.Reset, false);

    private void OnAutoLaunchChanged(object sender, RoutedEventArgs e)
    {
        _ctx.Host.Store.SaveSettings(_ctx.Settings);
        // OpenVR calls happen on the render thread; the overlay host applies this flag when it (re)connects.
        _ctx.Host.Vr.AutoLaunchRequested = _ctx.Settings.StartWithSteamVr;
    }
}
