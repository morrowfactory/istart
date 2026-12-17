using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace IStart;

internal static partial class ReliabilityTest
{
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern nint GetThreadDesktop(uint thread);
    [DllImport("user32.dll")] private static extern nint OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(nint desktop);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, uint message, nuint first, nint second);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetUserObjectInformation(nint handle, int index, StringBuilder value, uint length, out uint needed);
    private static string DesktopName(nint desktop)
    {
        var name = new StringBuilder(256);
        Check(desktop != 0 && GetUserObjectInformation(desktop, 2, name, 512, out _), "desktop identity must be readable");
        return name.ToString();
    }
    internal static async Task RunWindows(string output)
    {
        // Refuse to show even a test window on the user's input desktop.
        var desktop = DesktopName(GetThreadDesktop(GetCurrentThreadId()));
        Check(desktop.StartsWith("iStart-QA-", StringComparison.Ordinal), "requires a dedicated QA desktop");
        var input = OpenInputDesktop(0, false, 1);
        try { Check(desktop != DesktopName(input), "refusing the interactive input desktop"); }
        finally { if (input != 0) CloseDesktop(input); }
        Directory.CreateDirectory(output);
        VerifyShortcutConflict();
        var store = new LibraryStore(Path.Combine(output, "fixture", "library.json"));
        store.Change(s => { s.CustomMenuEnabled = false; s.ScreenshotShortcut = "关闭"; s.AutomaticUpdates = false; });
        var window = new MainWindow(store, false);
        var measurements = new List<double>();
        WinInput.Rect? firstShownBounds = null;
        window.IsVisibleChanged += (_, _) =>
        {
            if (window.IsVisible && firstShownBounds is null
                && WinInput.GetWindowRect(new WindowInteropHelper(window).Handle, out var bounds)) firstShownBounds = bounds;
        };
        try
        {
            Check(window.WindowStartupLocation == WindowStartupLocation.Manual, "first launch must not request centered placement");
            // Warm the bounded read before measuring display; no integration or hotkey registration.
            await window.DiscoverSoftware();
            foreach (var theme in new[] { "Windows", "Google" })
            {
                window.SetTheme(theme);
                for (var i = 0; i < 50; i++)
                {
                    if (i % 10 == 9) window.WindowState = WindowState.Minimized;
                    var screen = System.Windows.Forms.Screen.FromHandle(WinInput.GetForegroundWindow());
                    var area = screen.WorkingArea;
                    var point = i % 2 == 0 ? (WinInput.Point?)null : new WinInput.Point { X = area.Left + area.Width / 2, Y = area.Top + area.Height / 2 };
                    var started = Stopwatch.StartNew();
                    window.ShowMenu(point);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                    Check(window.IsVisible && window.WindowState == WindowState.Normal && window.Topmost,
                        $"{theme} cycle {i}: menu must be visible and restored");
                    Check(window.ActualWidth >= window.MinWidth && window.ActualHeight >= window.MinHeight,
                        $"{theme} cycle {i}: window must not collapse to a thin strip");
                    var handle = new WindowInteropHelper(window).Handle;
                    Check(WinInput.GetWindowRect(handle, out var rect) && rect.Bottom - rect.Top >= window.MinHeight,
                        $"{theme} cycle {i}: native window height must remain usable");
                    Check(rect.Left >= area.Left && rect.Left <= area.Left + 8
                        && rect.Bottom <= area.Bottom && rect.Bottom >= area.Bottom - 8,
                        $"{theme} cycle {i}: native-mode opening must stay at the work area's bottom left");
                    if (i == 0 && theme == "Windows")
                        Check(firstShownBounds is { } first && first.Left >= area.Left && first.Left <= area.Left + 8
                            && first.Bottom <= area.Bottom && first.Bottom >= area.Bottom - 8,
                            "first visible frame must already be at the bottom left");
                    // An inactive desktop cannot establish acceptance of foreground/input on the live desktop.
                    measurements.Add(started.Elapsed.TotalMilliseconds);
                    window.Hide();
                    // Simulate the old centered/saved position before the next opening.
                    WinInput.SetWindowPos(handle, 0, area.Left + area.Width / 3, area.Top + area.Height / 3, 0, 0, 0x15);
                    await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                }
            }
            measurements.Sort();
            File.WriteAllText(Path.Combine(output, "window-result.txt"),
                $"PASS: 100 bottom-left show/hide cycles in native mode across Windows/Google, including first visibility, centered prior positions, explicit monitor points, and ten minimized restores.\n" +
                $"Dispatch/layout duration: median {measurements[50]:F1} ms, p95 {measurements[95]:F1} ms, maximum {measurements[^1]:F1} ms.\n" +
                "Scope: separate inactive Windows desktop; no global hooks, synthetic keys/clicks, installation, or personal configuration writes. Live foreground/search input, Win interception, and text-deletion cause are not accepted by this check.\n");
        }
        finally { window.Close(); }
        var background = new MainWindow(new LibraryStore(Path.Combine(output, "background", "library.json")), false);
        try
        {
            background.ShowInBackground();
            Check(!background.IsVisible && !background.Topmost && !background.ShowActivated,
                "background startup must remain hidden without requesting foreground activation");
            background.ToggleLauncher();
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(background.ShowActivated && System.Windows.Input.FocusManager.GetFocusedElement(background) == background.FindName("SearchBox"),
                "an explicit open after background startup must request search focus");
            background.ToggleLauncher();
            File.AppendAllText(Path.Combine(output, "window-result.txt"), "通过：后台启动保持隐藏，唤醒时请求激活并指定搜索框。独立桌面验证截屏快捷键冲突、备用键、回切、关闭及消息分发。\n");
        }
        finally { background.Close(); }
        await VerifyTaskbarRestore(output);
        await VerifyStartPresentation(output);
        await VerifyCachedOpening(output);
        await VerifyScheduledActivity(output);
        SmokeTest.Run(Path.Combine(output, "core"));
    }

    private static void VerifyShortcutConflict()
    {
        // RegisterHotKey also sees shortcuts from the input desktop. Simulate ownership here.
        var occupied = new HashSet<uint> { 5 };
        var bindings = new Dictionary<int, uint>();
        int Register(nint window, int id, uint modifiers, uint key)
        {
            Check((modifiers & 0x4000) != 0 && key == 65, "仅自动使用防重复的 A 键组合");
            var mods = modifiers & 0xF;
            if (occupied.Contains(mods)) return 1409;
            bindings.Add(id, mods);
            return 0;
        }
        using var receiver = new HwndSource(new HwndSourceParameters("shortcut-test") { WindowStyle = 0 });
        var captures = 0;
        using var hotkey = new ScreenshotHotkey(receiver, () => captures++, Register, (_, id) => bindings.Remove(id));
        hotkey.Set("Alt+Shift+A");
        Check(hotkey.Active == "Ctrl+Alt+A" && hotkey.Status.Contains("Ctrl+Alt+A"), "主快捷键被占用，自动切换到备用键");
        var previous = bindings.Keys.Single();
        SendMessage(receiver.Handle, 0x0312, (nuint)previous, (65 << 16) | 3);
        Check(captures == 1, "备用键消息只触发一次回调");
        hotkey.Set("Alt+Shift+A");
        Check(bindings.Keys.Single() == previous && hotkey.Active == "Ctrl+Alt+A", "重试冲突不影响现有备用键");
        occupied.Clear();
        hotkey.Set("Alt+Shift+A");
        Check(hotkey.Active == "Alt+Shift+A", "释放冲突后恢复首选快捷键");
        var current = bindings.Keys.Single();
        SendMessage(receiver.Handle, 0x0312, (nuint)previous, (65 << 16) | 3);
        hotkey.Set("关闭");
        SendMessage(receiver.Handle, 0x0312, (nuint)current, (65 << 16) | 5);
        Check(captures == 1 && hotkey.Active == null && bindings.Count == 0, "关闭释放注册并忽略过期消息");
        occupied.UnionWith([3, 5, 7]);
        hotkey.Set("Alt+Shift+A");
        Check(hotkey.Active == null && bindings.Count == 0, "全部冲突时不抢占快捷键");
        occupied.Remove(7);
        hotkey.Set("Alt+Shift+A");
        Check(hotkey.Active == "Ctrl+Alt+Shift+A", "首选和首个备用冲突时采用第二备用键");
    }

    private sealed class StartPresentationWindow(LibraryStore store) : MainWindow(store, false)
    {
        internal void LoseActivationDuringOpen() => OnDeactivated(EventArgs.Empty);
    }

    private static async Task VerifyStartPresentation(string output)
    {
        var window = new StartPresentationWindow(new LibraryStore(Path.Combine(output, "start-presentation", "library.json")));
        try
        {
            foreach (var point in new WinInput.Point?[] { null, new() { X = 1, Y = 1 } })
            {
                window.ToggleMenu(point);
                window.LoseActivationDuringOpen();
                await Task.Delay(350);
                Check(window.IsVisible && window.Topmost && window.WindowState == WindowState.Normal,
                    "a deactivation during opening must not hide the Start menu");
                window.WindowState = WindowState.Minimized;
                window.ToggleMenu(point);
                Check(window.IsVisible && window.WindowState == WindowState.Normal,
                    "a minimized menu must be reopened by either Start entry");
                window.ToggleMenu(point);
                Check(!window.IsVisible && !window.Topmost,
                    "a repeated Start gesture must dismiss a shown menu, even without foreground focus");
            }
            File.AppendAllText(Path.Combine(output, "window-result.txt"),
                "PASS: both Start presentation callbacks survive transient deactivation, reopen a minimized window, and dismiss a visible menu without focus.\n");
        }
        finally { window.Close(); }
    }

    private static async Task VerifyTaskbarRestore(string output)
    {
        var store = new LibraryStore(Path.Combine(output, "restore", "library.json"));
        store.Change(s => { s.CustomMenuEnabled = false; s.AutomaticUpdates = false; s.ScreenshotShortcut = "关闭"; });
        var window = new MainWindow(store, false);
        try
        {
            window.ShowMenu(null);
            window.WindowState = WindowState.Minimized;
            window.Hide();
            var handle = new WindowInteropHelper(window).Handle;
            SendMessage(handle, 0x0112, 0xF120, 0);
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(window.IsVisible && window.WindowState == WindowState.Normal && window.Topmost && !WinInput.IsIconic(handle),
                "one taskbar restore command must show the cached menu without a second command");
            SendMessage(handle, 0x0112, 0xF120, 0);
            window.Hide();
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            Check(!window.IsVisible, "a stale restore request must not reopen a subsequently hidden menu");
            foreach (var entry in new[] { "launcher", "win-key", "start-button" })
            {
                window.ShowMenu(null);
                WinInput.ShowWindow(handle, 6); // SW_MINIMIZE
                window.Hide();
                Check(WinInput.IsIconic(handle), "the hidden test window must be minimized");
                if (entry == "launcher") window.ToggleLauncher();
                else window.ToggleMenu(entry == "win-key" ? null : new WinInput.Point { X = 1, Y = 1 });
                await Dispatcher.Yield(DispatcherPriority.ContextIdle);
                Check(WinInput.IsWindowVisible(handle) && !WinInput.IsIconic(handle)
                    && WinInput.GetWindowRect(handle, out var rect) && rect.Bottom - rect.Top >= window.MinHeight,
                    $"{entry} must restore the native window when WPF still reports Normal");
                if (entry == "launcher") window.ToggleLauncher();
                else window.ToggleMenu(entry == "win-key" ? null : new WinInput.Point { X = 1, Y = 1 });
                Check(!window.IsVisible && !window.Topmost, $"{entry} second press must dismiss the menu");
            }
            var click = new WinInput.Point { X = 168, Y = 1058 };
            Check(MainWindow.SameTaskbarClick(100, click, 450, click)
                && !MainWindow.SameTaskbarClick(100, click, 1000, click)
                && !MainWindow.SameTaskbarClick(100, click, 450, new() { X = 212, Y = 1058 }),
                "a delayed launcher handoff only completes the same taskbar dismissal");
            File.AppendAllText(Path.Combine(output, "window-result.txt"), "通过：先最小化再隐藏，三个入口都能恢复原生窗口，再次点击收起。对同一次点击产生的延迟唤醒去重。\n");
            store.Change(s => s.CustomMenuEnabled = true);
            var marker = Path.Combine(store.DirectoryPath, "session.active");
            File.WriteAllText(marker, "active");
            await window.InitializeStartMenu(false);
            Check(!File.Exists(marker) && new LibraryStore(Path.Combine(store.DirectoryPath, "library.json")).Library.CustomMenuEnabled
                && ((Button)window.FindName("EnableMenuButton")).Visibility == Visibility.Visible,
                "temporary recovery must preserve the preference while exposing the manual retry");
            File.AppendAllText(Path.Combine(output, "window-result.txt"), "通过：上次异常退出时保留原生入口，清理标记并保留接管偏好。\n");
            File.AppendAllText(Path.Combine(output, "window-result.txt"), "通过：单次任务栏恢复命令显示缓存菜单；随后收起会取消过期恢复。仅向隔离桌面的本进程窗口发送系统命令，未发送键鼠输入。\n");
        }
        finally { window.Close(); }
    }
}
