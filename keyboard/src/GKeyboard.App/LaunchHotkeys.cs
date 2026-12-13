using System.Diagnostics;
using System.Runtime.InteropServices;
using GKeyboard.Layouts;
using GKeyboard.Logging;

namespace GKeyboard.App;

/// <summary>Ctrl+Shift+Alt+F1..F4 launch shortcuts configured from the key-binding page.</summary>
public sealed class LaunchHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const int HotkeyBase = 0x474B; // "GK"

    private readonly HotkeyWindow _window = new();
    private readonly ILog _log;

    public LaunchHotkeys(ILog log)
    {
        _log = log;
    }

    public void Refresh(KeyboardController? controller)
    {
        for (int slot = 0; slot < KeyCatalog.LaunchSlots; slot++)
        {
            UnregisterHotKey(_window.Handle, HotkeyBase + slot);
            string command = controller?.GetLaunchCommand(slot) ?? "";
            if (string.IsNullOrWhiteSpace(command)) continue;

            if (!RegisterHotKey(_window.Handle, HotkeyBase + slot,
                    ModControl | ModShift | ModAlt, 0x70 + slot))
            {
                _log.Write($"RegisterHotKey failed for launch slot {slot + 1}");
                continue;
            }
        }

        _commands = Enumerable.Range(0, KeyCatalog.LaunchSlots)
            .Select(slot => controller?.GetLaunchCommand(slot) ?? "")
            .ToArray();
        _window.Commands = _commands;
    }

    private string[] _commands = Array.Empty<string>();

    public void Dispose()
    {
        for (int slot = 0; slot < KeyCatalog.LaunchSlots; slot++)
            UnregisterHotKey(_window.Handle, HotkeyBase + slot);
        _window.Dispose();
    }

    private static void Launch(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        try
        {
            Process.Start(new ProcessStartInfo(command) { UseShellExecute = true });
        }
        catch
        {
            // the target may have been removed; nothing else to do
        }
    }

    private sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        public string[] Commands = Array.Empty<string>();

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotkey)
            {
                int id = (int)m.WParam;
                int slot = id - HotkeyBase;
                if (slot >= 0 && slot < Commands.Length) Launch(Commands[slot]);
            }
            base.WndProc(ref m);
        }

        public void Dispose() => DestroyHandle();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, int vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hWnd, int id);
}
