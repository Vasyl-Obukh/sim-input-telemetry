using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using PedalOverlay.Core;
using PedalOverlay.Core.Profiles;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace PedalOverlay.App.Pages;

public partial class GamesPage : UserControl, ISettingsPage, IDisposable
{
    private readonly SettingsContext _ctx;
    private List<GameAssignment> _games = [];

    public GamesPage(SettingsContext ctx)
    {
        _ctx = ctx;
        DataContext = ctx;
        InitializeComponent();
        ctx.PropertyChanged += OnContextChanged;
        RebuildGames();
        Refresh();
    }

    private ProfileManager Profiles => _ctx.Host.Profiles;

    private void OnContextChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsContext.Selected)) RebuildGames();
        if (e.PropertyName is nameof(SettingsContext.Selected) or nameof(SettingsContext.Active)) Refresh();
    }

    private void RebuildGames()
    {
        _games = Games.All.Select(g => new GameAssignment(Profiles, _ctx.Selected, g, OnAssignmentChanged)).ToList();
        GameList.ItemsSource = _games;
    }

    private void OnAssignmentChanged()
    {
        foreach (var g in _games) g.Refresh();
        _ctx.NotifyProfilesChanged();
    }

    public void Refresh()
    {
        NextKeys.Keys = _ctx.Settings.Hotkeys.NextProfile;
        bool active = _ctx.SelectedIsActive;
        ActiveLine.IsOn = active;
        ActiveLine.Text = active ? "Active now" : $"Not active · “{_ctx.Active.Name}” is in use";
        DeleteButton.IsEnabled = !_ctx.Selected.IsDefault;
        DeleteButton.ToolTip = _ctx.Selected.IsDefault ? "The default profile can't be deleted" : null;

        var running = _ctx.Host.Detector.Current;
        foreach (var g in _games) g.IsRunning = g.Info.Id == running;
    }

    private void OnNameChanged(object sender, RoutedEventArgs e) => _ctx.NotifyProfilesChanged();

    private void OnActivate(object sender, RoutedEventArgs e)
    {
        Profiles.Activate(_ctx.Selected);
        _ctx.Refresh();
    }

    private void OnNew(object sender, RoutedEventArgs e) => Select(Profiles.Add(UniqueName("New profile"), Profiles.Default));

    private void OnDuplicate(object sender, RoutedEventArgs e) => Select(Profiles.Add(UniqueName(_ctx.Selected.Name + " copy"), _ctx.Selected));

    private void Select(Profile p)
    {
        _ctx.Selected = p;
        _ctx.NotifyProfilesChanged();
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private string UniqueName(string name)
    {
        string candidate = name;
        for (int i = 2; Profiles.Profiles.Any(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)); i++)
            candidate = $"{name} {i}";
        return candidate;
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        var p = _ctx.Selected;
        if (p.IsDefault) return;
        var box = new MessageBox
        {
            Title = "Delete profile",
            Content = $"Delete “{p.Name}”? Its games go back to the default profile.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            Owner = Window.GetWindow(this),
        };
        if (await box.ShowDialogAsync() != MessageBoxResult.Primary) return;
        Profiles.Remove(p);
        _ctx.Selected = Profiles.Active;
        _ctx.NotifyProfilesChanged();
        _ctx.Refresh();
    }

    public void Dispose() => _ctx.PropertyChanged -= OnContextChanged;
}
