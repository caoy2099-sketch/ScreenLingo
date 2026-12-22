using System.Windows.Interop;
using ScreenLingo.Core.System;

namespace ScreenLingo.App.Interop;

internal sealed class GlobalHotkeyManager : IDisposable
{
    private readonly HwndSource _messageWindow;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 100;
    private bool _disposed;

    public GlobalHotkeyManager()
    {
        var parameters = new HwndSourceParameters("ScreenLingoHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ParentWindow = new nint(-3) // HWND_MESSAGE
        };

        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);
    }

    public void ApplyBindings(IReadOnlyList<(string Label, string HotkeyText, Action Callback)> bindings)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        UnregisterAll();

        var registeredIds = new List<int>();
        try
        {
            foreach (var (label, hotkeyText, callback) in bindings)
            {
                if (string.IsNullOrWhiteSpace(hotkeyText))
                {
                    continue;
                }

                if (!HotkeyGesture.TryParse(hotkeyText, out var gesture, out string? error))
                {
                    throw new InvalidOperationException($"{label}快捷键“{hotkeyText}”无效：{error}");
                }

                int id = _nextId++;
                uint modifiers = (uint)(gesture.Modifiers | HotkeyModifiers.NoRepeat);
                if (!NativeMethods.RegisterHotKey(_messageWindow.Handle, id, modifiers, gesture.VirtualKey))
                {
                    throw new InvalidOperationException($"{label}快捷键“{gesture.ToCanonicalString()}”已被其他程序占用。");
                }

                registeredIds.Add(id);
                _handlers[id] = callback;
            }
        }
        catch
        {
            foreach (int id in registeredIds)
            {
                NativeMethods.UnregisterHotKey(_messageWindow.Handle, id);
                _handlers.Remove(id);
            }

            throw;
        }
    }

    public void UnregisterAll()
    {
        foreach (int id in _handlers.Keys.ToList())
        {
            NativeMethods.UnregisterHotKey(_messageWindow.Handle, id);
        }

        _handlers.Clear();
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == NativeMethods.WmHotkey)
        {
            int id = wParam.ToInt32();
            if (_handlers.TryGetValue(id, out var callback))
            {
                handled = true;
                callback();
            }
        }

        return nint.Zero;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();
        _messageWindow.RemoveHook(WndProc);
        _messageWindow.Dispose();
    }
}
