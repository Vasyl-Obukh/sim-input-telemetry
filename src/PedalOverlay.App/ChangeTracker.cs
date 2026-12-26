using System.Collections.Specialized;
using System.ComponentModel;
using System.Reflection;
using System.Windows.Threading;

namespace PedalOverlay.App;

/// <summary>
/// Watches an object graph of INotifyPropertyChanged / INotifyCollectionChanged objects and invokes a
/// callback (debounced) after anything changes. Used to autosave profiles and settings.
/// </summary>
public sealed class ChangeTracker
{
    private readonly DispatcherTimer _timer;
    private readonly HashSet<object> _hooked = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, object> _rootOf = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _dirtyRoots = new(ReferenceEqualityComparer.Instance);
    private readonly Action<object> _save;

    public ChangeTracker(Action<object> save, TimeSpan delay)
    {
        _save = save;
        _timer = new DispatcherTimer { Interval = delay };
        _timer.Tick += (_, _) => Flush();
    }

    public void Watch(object root) => Hook(root, root);

    public void Flush()
    {
        _timer.Stop();
        var roots = _dirtyRoots.ToList();
        _dirtyRoots.Clear();
        foreach (var r in roots) _save(r);
    }

    private void Hook(object obj, object root)
    {
        if (!_hooked.Add(obj)) return;
        _rootOf[obj] = root;
        if (obj is INotifyPropertyChanged npc) npc.PropertyChanged += OnChanged;
        if (obj is INotifyCollectionChanged ncc) ncc.CollectionChanged += OnCollectionChanged;

        foreach (var prop in obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0) continue;
            if (!typeof(INotifyPropertyChanged).IsAssignableFrom(prop.PropertyType) &&
                !typeof(INotifyCollectionChanged).IsAssignableFrom(prop.PropertyType)) continue;
            if (prop.GetValue(obj) is { } child) Hook(child, root);
        }
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => MarkDirty(sender);

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => MarkDirty(sender);

    private void MarkDirty(object? sender)
    {
        if (sender is null || !_rootOf.TryGetValue(sender, out var root)) return;
        _dirtyRoots.Add(root);
        _timer.Stop();
        _timer.Start();
    }
}
