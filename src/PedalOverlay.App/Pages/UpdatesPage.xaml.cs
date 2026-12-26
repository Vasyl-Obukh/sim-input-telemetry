using System.Windows;
using System.Windows.Controls;

namespace PedalOverlay.App.Pages;

public partial class UpdatesPage : UserControl
{
    private readonly SettingsContext _ctx;

    public UpdatesPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();
    }

    private async void OnCheck(object sender, RoutedEventArgs e) => await _ctx.Updates.CheckAsync();

    private void OnRestart(object sender, RoutedEventArgs e) => _ctx.Updates.RestartToUpdate();

    private void OnReleases(object sender, RoutedEventArgs e) => _ctx.Updates.OpenReleases();
}
