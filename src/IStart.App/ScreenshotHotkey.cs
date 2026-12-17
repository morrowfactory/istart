using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace IStart;

internal sealed class ScreenshotHotkey : IDisposable
{
    internal static readonly string[] Choices = ["Alt+Shift+A", "Ctrl+Alt+A", "Ctrl+Shift+S", "Ctrl+Alt+Shift+A", "关闭"];
    private const int HotkeyAlreadyRegistered = 1409;
    private int id = 0x4953;
    private readonly HwndSource source;
    private readonly Action capture;
    private readonly Func<nint, int, uint, uint, int> register;
    private readonly Func<nint, int, bool> unregister;
    private string preferred = "关闭";
    internal string? Active { get; private set; }
    internal string Status => Binding(preferred).Key == 0 ? L.T("截屏快捷键已关闭。")
        : Active == preferred ? L.F("截屏快捷键：{0}", Active)
        : Active != null ? L.F("{0} 暂不可用，当前截屏请按 {1}。", preferred, Active)
        : L.T("截屏快捷键不可用，请换一个组合或点击菜单中的剪刀。");
    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(nint window, int id);

    internal ScreenshotHotkey(HwndSource source, Action capture,
        Func<nint, int, uint, uint, int>? register = null, Func<nint, int, bool>? unregister = null)
    {
        this.source = source;
        this.capture = capture;
        this.register = register ?? ((window, id, mods, key) =>
            RegisterHotKey(window, id, mods, key) ? 0 : Marshal.GetLastPInvokeError());
        this.unregister = unregister ?? UnregisterHotKey;
        source.AddHook(HandleMessage);
    }
    internal static (uint Modifiers, uint Key) Binding(string? shortcut) => shortcut switch
    {
        "Alt+Shift+A" => (0x0001 | 0x0004, 0x41),
        "Ctrl+Alt+A" => (0x0002 | 0x0001, 0x41),
        "Ctrl+Shift+S" => (0x0002 | 0x0004, 0x53),
        "Ctrl+Alt+Shift+A" => (0x0001 | 0x0002 | 0x0004, 0x41),
        _ => (0, 0)
    };
    internal void Set(string shortcut)
    {
        preferred = shortcut;
        if (Binding(shortcut).Key == 0) { Release(); return; }
        if (shortcut == Active) return;
        var error = TryRegister(shortcut);
        // Preserve a working binding on conflicts. Never auto-bind Ctrl+Shift+S (Save As).
        if (error == HotkeyAlreadyRegistered && Active is null)
        {
            foreach (var fallback in new[] { "Ctrl+Alt+A", "Ctrl+Alt+Shift+A" })
                if (fallback != shortcut && TryRegister(fallback) != HotkeyAlreadyRegistered) break;
        }
        RuntimeLog.Write($"screenshot-hotkey preferred={preferred} active={Active ?? "none"} preferredError={error}");
    }
    private int TryRegister(string shortcut)
    {
        var (modifiers, key) = Binding(shortcut);
        // Switch IDs so a queued message for the previous binding cannot start a capture.
        var next = id ^ 1;
        var error = register(source.Handle, next, modifiers | 0x4000, key);
        if (error != 0) return error;
        Release();
        id = next;
        Active = shortcut;
        return 0;
    }
    private void Release()
    {
        if (Active is not null) unregister(source.Handle, id);
        Active = null;
    }
    private nint HandleMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0x0312 && wParam == id && Active is not null)
        {
            var (modifiers, key) = Binding(Active);
            if (((uint)lParam & 0xFFFF000F) != ((key << 16) | modifiers)) return 0;
            handled = true;
            RuntimeLog.Write("screenshot-hotkey triggered");
            capture();
        }
        return 0;
    }
    public void Dispose()
    {
        Release();
        source.RemoveHook(HandleMessage);
    }
}
