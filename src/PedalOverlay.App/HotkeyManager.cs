using System.Windows.Input;
using System.Windows.Interop;
using PedalOverlay.Core;
using PedalOverlay.Core.Settings;

namespace PedalOverlay.App;

public enum GlobalAction
{
    ToggleEdit,
    ToggleVisible,
    NextProfile,
}

/// <summary>
/// System-wide hotkeys via RegisterHotKey, so they work while the game has focus. Only the global
/// actions stay registered; the edit keys are claimed only while edit mode is on, so they don't steal
/// keys from the game the rest of the time.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _handlers = new();
    private readonly List<int> _editIds = new();
    private readonly List<int> _globalIds = new();
    private int _nextId = 1;

    public event Action<GlobalAction>? Global;
    public event Action<EditAction, bool>? Edit;

    /// <summary>Bindings that could not be registered (e.g. taken by another app).</summary>
    public List<string> Failures { get; } = new();

    public HotkeyManager()
    {
        // Message-only window: receives WM_HOTKEY, never shown.
        var p = new HwndSourceParameters("PedalOverlayHotkeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 };
        _window = new HwndSource(p);
        _window.AddHook(WndProc);
    }

    public bool EditKeysActive { get; private set; }

    public void RegisterGlobal(HotkeySettings keys)
    {
        foreach (var id in _globalIds) Unregister(id);
        _globalIds.Clear();
        Failures.Clear();
        RegisterInto(_globalIds, keys.ToggleEdit, () => Global?.Invoke(GlobalAction.ToggleEdit), repeat: false);
        RegisterInto(_globalIds, keys.ToggleVisible, () => Global?.Invoke(GlobalAction.ToggleVisible), repeat: false);
        RegisterInto(_globalIds, keys.NextProfile, () => Global?.Invoke(GlobalAction.NextProfile), repeat: false);
    }

    public void SetEditKeys(bool active, HotkeySettings keys)
    {
        foreach (var id in _editIds) Unregister(id);
        _editIds.Clear();
        EditKeysActive = active;
        if (!active) return;

        uint fineMod = TryParse(keys.FineModifier + "+A", out var fm, out _) ? fm : Native.MOD_CONTROL;
        foreach (var (action, binding) in keys.EditBindings())
        {
            if (!TryParse(binding, out uint mods, out uint vk)) { Failures.Add(binding); continue; }
            var a = action;
            RegisterRaw(_editIds, mods, vk, () => Edit?.Invoke(a, false), binding);
            RegisterRaw(_editIds, mods | fineMod, vk, () => Edit?.Invoke(a, true), binding);

            // With NumLock off the numpad sends navigation keys; claim those too while editing.
            if (NumLockOffEquivalent(vk) is uint alt)
            {
                RegisterRaw(_editIds, mods, alt, () => Edit?.Invoke(a, false), null);
                RegisterRaw(_editIds, mods | fineMod, alt, () => Edit?.Invoke(a, true), null);
            }
        }
    }

    public void UnregisterAll()
    {
        foreach (var id in _globalIds.Concat(_editIds)) Unregister(id);
        _globalIds.Clear();
        _editIds.Clear();
    }

    private void RegisterInto(List<int> ids, string binding, Action handler, bool repeat)
    {
        if (!TryParse(binding, out uint mods, out uint vk))
        {
            Failures.Add($"{binding} (not a valid key)");
            return;
        }
        RegisterRaw(ids, repeat ? mods : mods | Native.MOD_NOREPEAT, vk, handler, binding);
    }

    private void RegisterRaw(List<int> ids, uint mods, uint vk, Action handler, string? label)
    {
        int id = _nextId++;
        if (Native.RegisterHotKey(_window.Handle, id, mods, vk))
        {
            _handlers[id] = handler;
            ids.Add(id);
        }
        else if (label is not null)
        {
            Failures.Add($"{label} (in use by another app)");
        }
    }

    private void Unregister(int id)
    {
        Native.UnregisterHotKey(_window.Handle, id);
        _handlers.Remove(id);
    }

    /// <summary>Parses "Ctrl+Alt+E", "NumPad8", "Shift+F9" into RegisterHotKey modifiers and a virtual key.</summary>
    public static bool TryParse(string? text, out uint mods, out uint vk)
    {
        mods = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift": mods |= Native.MOD_SHIFT; break;
                case "win": mods |= Native.MOD_WIN; break;
                default: return false;
            }
        }
        if (!Enum.TryParse<Key>(parts[^1], true, out var key) || key == Key.None) return false;
        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        return vk != 0;
    }

    private static uint? NumLockOffEquivalent(uint vk) => vk switch
    {
        0x68 => 0x26, // NumPad8 -> Up
        0x62 => 0x28, // NumPad2 -> Down
        0x64 => 0x25, // NumPad4 -> Left
        0x66 => 0x27, // NumPad6 -> Right
        0x69 => 0x21, // NumPad9 -> PageUp
        0x63 => 0x22, // NumPad3 -> PageDown
        0x67 => 0x24, // NumPad7 -> Home
        0x61 => 0x23, // NumPad1 -> End
        0x65 => 0x0C, // NumPad5 -> Clear
        _ => null,
    };

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var handler))
        {
            handled = true;
            handler();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _handlers.Keys.ToList()) Unregister(id);
        _window.RemoveHook(WndProc);
        _window.Dispose();
    }
}
