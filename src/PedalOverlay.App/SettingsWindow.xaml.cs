using System.Windows;
using System.Windows.Data;
using PedalOverlay.App.Pages;
using PedalOverlay.Core.Profiles;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Controls;

namespace PedalOverlay.App;

public partial class SettingsWindow : FluentWindow
{
    private readonly AppHost _host;
    private readonly SettingsContext _ctx;
    private readonly PageProvider _pages;

    public SettingsWindow(AppHost host)
    {
        _host = host;
        _ctx = new SettingsContext(host);
        DataContext = _ctx;
        InitializeComponent();
        TitleIcon.Source = AppIcon.Render(32);

        _pages = new PageProvider(_ctx);
        Nav.SetPageProviderService(_pages);
        Loaded += (_, _) => Nav.Navigate(typeof(WidgetPage));

        host.StatusChanged += OnStatusChanged;
        host.Profiles.ActiveChanged += OnActiveChanged;
        _ctx.ProfilesChanged += RefreshProfileList;
        Closed += (_, _) =>
        {
            host.StatusChanged -= OnStatusChanged;
            host.Profiles.ActiveChanged -= OnActiveChanged;
            _ctx.ProfilesChanged -= RefreshProfileList;
            _pages.Dispose();
        };
    }

    /// <summary>The preview only renders while the Widget page is on screen.</summary>
    public bool PreviewVisible => IsVisible && WindowState != WindowState.Minimized && _pages.Widget?.IsVisible == true;

    private void OnStatusChanged()
    {
        _ctx.Refresh();
        _pages.Refresh();
    }

    private void OnActiveChanged(Profile p) => _ctx.Refresh();

    private void RefreshProfileList()
    {
        var selected = _ctx.Selected;
        CollectionViewSource.GetDefaultView(_ctx.Profiles).Refresh();
        ProfilePicker.SelectedItem = selected;
    }

    /// <summary>Creates each page once, with the shared context, and keeps it for the window's lifetime.</summary>
    private sealed class PageProvider(SettingsContext ctx) : INavigationViewPageProvider, IDisposable
    {
        private readonly Dictionary<Type, FrameworkElement> _pages = [];

        public WidgetPage? Widget => _pages.GetValueOrDefault(typeof(WidgetPage)) as WidgetPage;

        public object? GetPage(Type pageType)
        {
            if (!_pages.TryGetValue(pageType, out var page))
            {
                page = (FrameworkElement)Activator.CreateInstance(pageType, ctx)!;
                _pages[pageType] = page;
            }
            return page;
        }

        public void Refresh()
        {
            foreach (var p in _pages.Values.OfType<ISettingsPage>()) p.Refresh();
        }

        public void Dispose()
        {
            foreach (var p in _pages.Values.OfType<IDisposable>()) p.Dispose();
        }
    }
}
