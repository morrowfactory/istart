using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IStart;

internal static partial class SmokeTest
{
    public static void Run(string output)
    {
        Directory.CreateDirectory(output);
        var fixture = Path.Combine(output, "fixture");
        Directory.CreateDirectory(fixture);
        var file = Path.Combine(fixture, "中文 文档.txt");
        var second = Path.Combine(fixture, "第二项.txt");
        File.WriteAllText(file, "source must remain intact");
        File.WriteAllText(second, "second");
        var config = Path.Combine(fixture, "config", "library.json");
        var store = new LibraryStore(config);
        store.Change(s => s.Language = "zh-CN");
        Check(store.AddPaths([file, second, fixture], Guid.Empty) == 3, "文件和文件夹添加");
        Check(store.AddPaths([file.ToUpperInvariant()], Guid.Empty) == 0, "重复项去重");
        var category = Guid.NewGuid();
        var another = Guid.NewGuid();
        store.Change(s => { s.Categories.Add(new(category, "工作")); s.Categories.Add(new(another, "个人")); });
        var entry = store.Library.Entries[1];
        store.Move(entry.Id, category, store.Library.Entries[0].Id);
        store.MoveCategory(another, category);
        var loaded = new LibraryStore(config);
        Check(loaded.Library.Entries[0].Id == entry.Id && loaded.Library.Entries[0].CategoryId == category, "顺序与分类持久化");
        Check(loaded.Library.Categories[1].Id == another, "分类排序持久化");
        loaded.Change(s => s.Entries.RemoveAll(e => e.Id == entry.Id));
        Check(File.ReadAllText(second) == "second", "移除不删除源文件");
        File.WriteAllText(config, "invalid json");
        Check(new LibraryStore(config).Recovered, "损坏配置从备份恢复");
        File.WriteAllText(config, "{\"SchemaVersion\":99}");
        try { _ = new LibraryStore(config); throw new Exception("不应覆盖未知配置版本"); }
        catch (NotSupportedException) { }

        // Persistence failure must leave the in-memory state unchanged.
        var blocked = Path.Combine(fixture, "blocked");
        File.WriteAllText(blocked, "not a directory");
        var failed = new LibraryStore(Path.Combine(blocked, "library.json"));
        try { failed.AddPaths([file], Guid.Empty); throw new Exception("预期保存失败"); }
        catch (IOException) { Check(failed.Library.Entries.Count == 0, "保存失败回退内存状态"); }

        VerifySoftwareDiscovery(fixture);
        VerifyFreeCadDocuments(fixture);
        VerifyActivityResilience(fixture);
        VerifyWebsiteHistory(fixture);
        VerifyUpdater(fixture);
        VerifyAutomaticUpdates(output, fixture);
        VerifyCompatibility();
        VerifyScreenshot(output);
        Check(ComputerItems.IsControlPanelCategory(ComputerItems.ControlPanel[6..] + "\\5")
            && !ComputerItems.IsControlPanelCategory(ComputerItems.ControlPanel[6..] + "\\7")
            && !ComputerItems.IsControlPanelCategory(ComputerItems.ControlPanel[6..] + "\\0"), "控制面板仅允许七个大类，排除轻松使用及全部子项");
        var recentFolder = Path.Combine(fixture, "recent");
        Directory.CreateDirectory(recentFolder);
        ShellShortcut.CreateFixture(Path.Combine(recentFolder, "文档.lnk"), file);
        ShellShortcut.CreateFixture(Path.Combine(recentFolder, "重复.lnk"), file);
        ShellShortcut.CreateFixture(Path.Combine(recentFolder, "不存在.lnk"), Path.Combine(fixture, "missing.txt"));
        ShellShortcut.CreateFixture(Path.Combine(recentFolder, "目录.lnk"), fixture);
        var recentFiles = RecentDocuments.Read(CancellationToken.None, recentFolder);
        Check(recentFiles.Count == 1 && recentFiles[0].Target == file, "Windows 最近文档读取、去重和无效目标过滤");
        var libreConfig = Path.Combine(fixture, "history.xcu");
        File.WriteAllText(libreConfig, $"<items xmlns:oor=\"http://openoffice.org/2001/registry\"><item oor:path=\"/org.openoffice.Office.Histories/Histories/org.openoffice.Office.Histories:HistoryInfo['PickList']/OrderList\"><node oor:name=\"0\"><prop oor:name=\"HistoryItemRef\"><value>{System.Security.SecurityElement.Escape(new Uri(file).AbsoluteUri)}</value></prop></node></item></items>");
        Check(LibreOfficeDocuments.Read(CancellationToken.None, libreConfig).Single().Target == file, "LibreOffice 独立最近文档读取与 URI 解码");
        using (var recentTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            var systemRecent = RecentDocuments.Read(recentTimeout.Token);
            File.WriteAllText(Path.Combine(output, "recent-sources.txt"), $"跨软件有效最近文件：{systemRecent.Count}；图片：{systemRecent.Count(r => new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" }.Contains(Path.GetExtension(r.Target), StringComparer.OrdinalIgnoreCase))}；办公文档：{systemRecent.Count(r => new[] { ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp" }.Contains(Path.GetExtension(r.Target), StringComparer.OrdinalIgnoreCase))}");
            File.AppendAllText(Path.Combine(output, "recent-sources.txt"), $"；LibreOffice 有效条目：{LibreOfficeDocuments.Read(recentTimeout.Token).Count}；WPS 有效条目：{WpsDocuments.Read(recentTimeout.Token).Count}；FreeCAD 有效条目：{FreeCadDocuments.Read(recentTimeout.Token).Count}");
        }
        var ownRecent = new LaunchRecord(file, "自定义名称", DateTimeOffset.UtcNow.AddMinutes(1), 2);
        Check(RecentDocuments.Merge([ownRecent], recentFiles).Single() == ownRecent, "合并最近记录保留最新且去重");
        Check(RecentDocuments.Files([ownRecent, new(fixture, "目录", DateTimeOffset.UtcNow, 9),
            new(Path.Combine(fixture, "missing.txt"), "失效", DateTimeOffset.UtcNow, 1)], recentFiles).Single() == ownRecent,
            "最近文件过滤自身文件夹与失效记录，保留文件去重");
        Check(FrequentFolders.Read(CancellationToken.None, recentFolder).Single().Target == fixture,
            "Windows 文件夹历史独立读取，不混入最近文件");
        var highFolder = Path.Combine(fixture, "高频目录");
        var newFolder = Path.Combine(fixture, "新近目录");
        Directory.CreateDirectory(highFolder);
        Directory.CreateDirectory(newFolder);
        var pinnedFolder = new MenuEntry(Guid.NewGuid(), fixture, "手动固定", Guid.Empty);
        LaunchRecord[] folderOwn = [new(highFolder, "高频", DateTimeOffset.UtcNow.AddDays(-1), 12)];
        LaunchRecord[] folderExternal = [new(newFolder, "新近", DateTimeOffset.UtcNow, 1),
            new(highFolder, "重复", DateTimeOffset.UtcNow, 1), new(fixture, "已固定", DateTimeOffset.UtcNow.AddMinutes(1), 1)];
        var folderResults = FrequentFolders.Build([pinnedFolder], folderOwn, folderExternal, 3, Guid.Empty, new HashSet<string>());
        Check(folderResults.Count == 3 && folderResults[0].Target == highFolder && folderResults.Contains(pinnedFolder),
            "常用文件夹高频在前，固定入口保留且去重");
        Check(FrequentFolders.Build([pinnedFolder], folderOwn, folderExternal, 1, Guid.Empty, new HashSet<string>()).Single().Target == highFolder,
            "常用文件夹容量限制与频率排序");
        Check(FrequentFolders.Build([pinnedFolder], folderOwn, folderExternal, 3, Guid.Empty, new HashSet<string>(), recent: true)[0].Target == fixture,
            "最近文件夹按实际目录记录时间排序");
        Check(FrequentFolders.Build([pinnedFolder], folderOwn, folderExternal, 3, Guid.Empty, new HashSet<string> { highFolder }).All(e => e.Target != highFolder),
            "隐藏本次文件夹建议");
        store.Change(s => s.ShowWindowsRecentDocuments = false);
        Check(!new LibraryStore(config).Library.ShowWindowsRecentDocuments, "Windows 最近文档开关持久化");
        store.Change(s => s.ShowWindowsRecentDocuments = true);
        var work = new Rect(0, 0, 1920, 1032);
        var size = new Size(740, 660);
        var bottom = MenuPlacement.Calculate(work, size);
        Check(bottom.Left == 8 && bottom.Bottom == 1024, "菜单固定工作区左下角，不跟随居中开始按钮或鼠标");
        Check(MenuPlacement.Calculate(new Rect(0, 48, 1920, 1032), size).Bottom == 1072,
            "顶部任务栏时仍按工作区左下角定位");
        Check(MenuPlacement.Calculate(new Rect(48, 0, 1872, 1080), size).Left == 56,
            "左侧任务栏不遮挡菜单");
        var negative = new Rect(-1280, 0, 1280, 984);
        var negativeMenu = MenuPlacement.Calculate(negative, size);
        Check(negative.Contains(negativeMenu) && negativeMenu.Left == -1272 && negativeMenu.Bottom == 976,
            "负坐标屏幕固定左下角并约束边缘");
        store.Change(s => s.HiddenSoftware.Add("hidden-shortcut"));
        var preferences = new LibraryStore(config);
        Check(preferences.Library.HiddenSoftware.Contains("hidden-shortcut"), "软件隐藏项持久化");

        var upgrade = Path.Combine(fixture, "upgrade.json");
        File.WriteAllText(upgrade, System.Text.Json.JsonSerializer.Serialize(store.Library).Replace("\"SchemaVersion\":2", "\"SchemaVersion\":1"));
        var migrated = new LibraryStore(upgrade);
        Check(migrated.Library.SchemaVersion == 2 && migrated.Library.Entries.Count == store.Library.Entries.Count, "版本一收藏迁移");
        migrated.RecordLaunch(file, "测试");
        migrated.RecordLaunch(file, "测试");
        Check(new LibraryStore(upgrade).Library.Launches.Single().Count == 2, "自身启动次数持久化");
        migrated.Change(s => s.RecordLaunches = false);
        migrated.RecordLaunch(second, "不记录");
        Check(migrated.Library.Launches.Count == 1, "关闭记录生效");
        migrated.Change(s => s.RecordLaunches = true);
        for (var i = 0; i < 101; i++) migrated.RecordLaunch("fixture-" + i, "测试 " + i);
        Check(migrated.Library.Launches.Count == 100, "最近记录有界");
        migrated.DeleteCategory(category);
        Check(migrated.Library.Entries.All(e => e.CategoryId != category) && migrated.Library.Entries.Count == store.Library.Entries.Count, "删除分类保留收藏");
        migrated.Change(s => s.Launches.Clear());
        Check(migrated.Library.Entries.Count == store.Library.Entries.Count, "清除记录保留收藏");
        var gesture = new WinKeyGesture();
        Check(!gesture.Update(0x5B, true, false) && gesture.Update(0x5B, false, false), "单独 Win 键");
        gesture.Update(0x5B, true, false); gesture.Update(0x52, true, false);
        Check(!gesture.Update(0x5B, false, false), "Win 组合键保留");
        foreach (var action in new[] { SystemAction.Restart, SystemAction.ShutDown })
        {
            var arguments = SystemActions.Arguments(action);
            Check(!arguments.Contains("/f") && arguments[^1] == "0", "电源不强制结束应用");
        }

        var program = Path.Combine(fixture, "示例程序.exe");
        File.WriteAllText(program, "fixture only, never executed");
        store.AddPaths([program], Guid.Empty);
        var originalOrder = store.Library.Entries.ToArray();
        var appCandidates = Enumerable.Range(0, 40).Select(i => new SoftwareCandidate("软件" + i, "app-" + i, "exe-" + i)).ToList();
        var usage = Enumerable.Range(0, 40).ToDictionary(i => "exe-" + i, i => i + 1, StringComparer.OrdinalIgnoreCase);
        var appResults = MySoftware.Build([], appCandidates, [], usage, new HashSet<string>());
        Check(appResults.Count == 30 && appResults[0].Target == "app-39" && appResults[^1].Target == "app-10", "我的软件按使用活动降序且最多三十项");
        Check(MySoftware.Build([], appCandidates, [], new Dictionary<string, int>(), new HashSet<string>()).Count == 0, "无活动依据不填充已安装软件推荐");
        Check(MySoftware.Build([], appCandidates, [], usage, new HashSet<string> { "app-39" })[0].Target == "app-38", "我的软件隐藏项排除");
        Check(MySoftware.Build([], appCandidates, [], usage, new HashSet<string>(), "exe-0").Single().Target == "app-0",
            "搜索程序路径先于前 30 名限制");
        var requests = new List<string>();
        var denyLaunch = false;
        var window = new MainWindow(store, false)
        {
            StartEntry = info =>
            {
                Check(info.UseShellExecute && info.ArgumentList.Count == 0 && info.Arguments.Length == 0, "入口直接交给 Windows 打开");
                requests.Add(info.FileName);
                if (denyLaunch) throw new System.ComponentModel.Win32Exception(5);
                return null; // Windows may activate an existing instance.
            }
        };
        var groupedList = (System.Windows.Controls.ListBox)window.FindName("EntryList");
        Check(groupedList.Items.OfType<MenuEntry>().Single().Target == program && store.Library.Entries.SequenceEqual(originalOrder), "我的软件仅显示程序，不改原入口顺序");
        var navigation = (System.Windows.Controls.ListBox)window.FindName("CategoryList");
        var priorLaunches = store.Library.Launches.ToList();
        var shortcut = Path.Combine(fixture, "示例 软件.lnk");
        File.WriteAllText(shortcut, "fixture only, never executed");
        var appTargets = new[] { @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App",
            @"shell:AppsFolder\Example_1234567890123!App", program, shortcut };
        foreach (var target in appTargets) window.OpenEntry(new(Guid.NewGuid(), target, "测试", Guid.Empty));
        Check(requests.SequenceEqual(appTargets) && appTargets.All(t => store.Library.Launches.Single(l => l.Target == t).Count == 1),
            "记事本、其他商店应用、程序与快捷方式保留原始目标且只记录一次");
        denyLaunch = true;
        window.OpenEntry(new(Guid.NewGuid(), appTargets[0], "记事本", Guid.Empty));
        Check(requests.Count == appTargets.Length + 1 && store.Library.Launches.Single(l => l.Target == appTargets[0]).Count == 1
            && window.StatusText.Text.Contains("拒绝"), "拒绝启动时提示原因，不重试、不增加使用次数");
        denyLaunch = false;
        store.Change(s =>
        {
            s.ShowWindowsRecentDocuments = false;
            s.Launches = [new(file, "文件", DateTimeOffset.UtcNow, 1), new(fixture, "目录", DateTimeOffset.UtcNow, 9), new(program, "程序", DateTimeOffset.UtcNow, 3)];
        });
        navigation.SelectedIndex = 1;
        Check(groupedList.Items.OfType<MenuEntry>().Single().Target == file, "最近打开界面仅显示文件，不显示目录和程序");
        navigation.SelectedItem = navigation.Items.OfType<MenuCategory>().Single(c => c.Name == "常用文件夹");
        Check(groupedList.Items.OfType<MenuEntry>().Single().Target == fixture, "常用文件夹界面过滤程序与文件并保留固定目录");
        var activitySort = (System.Windows.Controls.Button)window.FindName("ActivitySortButton");
        activitySort.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(store.Library.FoldersRecentFirst && activitySort.ToolTip.ToString()!.Contains("最近打开"), "文件夹同页切换最近并保存");
        window.websiteHistory = WebsiteHistory.Read(CancellationToken.None, [Path.Combine(fixture, "Chrome History"), Path.Combine(fixture, "Edge History")]);
        navigation.SelectedItem = navigation.Items.OfType<MenuCategory>().Single(c => c.Name == "我的网站");
        Check(groupedList.Items.OfType<MenuEntry>().First().Target == "https://work.example/", "网站页面默认常用排序");
        activitySort.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(store.Library.WebsitesRecentFirst && groupedList.Items.OfType<MenuEntry>().First().Target == "https://recent.example/", "网站同页切换最近并保存");
        Check(navigation.Items.OfType<MenuCategory>().Select(c => c.Name).SequenceEqual(new[] { "我的软件", "最近打开", "常用文件夹", "我的网站", "我的电脑" }), "五个固定入口，无未分类和自定义分类");
        navigation.SelectedIndex = 0;
        store.Change(s => { s.ShowWindowsRecentDocuments = true; s.Launches = priorLaunches; });
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(712, 604));
        content.Arrange(new Rect(0, 0, 712, 604));
        content.UpdateLayout();
        var bitmap = new RenderTargetBitmap(740, 660, 96, 96, PixelFormats.Pbgra32);
        var backdrop = new DrawingVisual();
        using (var context = backdrop.RenderOpen()) context.DrawRectangle(new SolidColorBrush(Color.FromRgb(250, 252, 255)), null, new Rect(0, 0, 740, 660));
        bitmap.Render(backdrop);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(Path.Combine(output, "menu.png"))) encoder.Save(stream);
        ((System.Windows.Controls.Button)window.FindName("ViewToggle")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        content.Measure(new Size(712, 604));
        content.Arrange(new Rect(0, 0, 712, 604));
        content.UpdateLayout();
        Check(store.Library.IconView, "图标视图切换持久化");
        var icons = new RenderTargetBitmap(740, 660, 96, 96, PixelFormats.Pbgra32);
        icons.Render(backdrop); icons.Render(content);
        var iconEncoder = new PngBitmapEncoder(); iconEncoder.Frames.Add(BitmapFrame.Create(icons));
        using (var stream = File.Create(Path.Combine(output, "menu-icons.png"))) iconEncoder.Save(stream);
        content.Measure(new Size(592, 484));
        content.Arrange(new Rect(0, 0, 592, 484));
        content.UpdateLayout();
        foreach (var name in new[] { "SearchBox", "ViewToggle", "ModeStatus", "EntryList" })
        {
            var control = (FrameworkElement)window.FindName(name);
            var bounds = control.TransformToAncestor(content).TransformBounds(new Rect(control.RenderSize));
            Check(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= 592 && bounds.Bottom <= 484,
                "紧凑尺寸控件边界：" + name);
        }
        var compact = new RenderTargetBitmap(620, 540, 96, 96, PixelFormats.Pbgra32);
        compact.Render(backdrop); compact.Render(content);
        var compactEncoder = new PngBitmapEncoder(); compactEncoder.Frames.Add(BitmapFrame.Create(compact));
        using (var stream = File.Create(Path.Combine(output, "menu-compact.png"))) compactEncoder.Save(stream);
        var search = (System.Windows.Controls.TextBox)window.FindName("SearchBox");
        window.candidates = Enumerable.Range(0, 40).Select(i => new SoftwareCandidate("应用" + i, "missing-" + i)).Append(new("Codex", "missing-codex")).ToList();
        search.Text = "codex";
        Check(groupedList.Items.Count == 1, "搜索软件忽略大小写");
        search.Text = "应用";
        Check(groupedList.Items.Count == 30, "我的软件搜索最多三十项");
        search.Text = "没有匹配项";
        Check(groupedList.Items.Count == 0, "软件无匹配结果");
        window.candidates = [new("ChatGPT", @"shell:AppsFolder\OpenAI.Codex_test!App")];
        search.Text = "Codex";
        Check(groupedList.Items.Count == 1, "商店应用标识搜索");
        window.candidates = [new("示例", "example.lnk", "sample-code.exe", RegisteredIds: ["Vendor.DesignTool"])];
        window.softwareUsage = new(StringComparer.OrdinalIgnoreCase) { ["Vendor.DesignTool"] = 17 };
        search.Text = "designTool";
        Check(groupedList.Items.OfType<MenuEntry>().Single().Activity == L.F("Windows 切换计数 {0}", 17),
            "注册标识命中后保留使用记录");
        search.Text = "sample-code";
        Check(groupedList.Items.Count == 1, "主界面保留按可执行文件名匹配的结果");
        search.Clear();
        Check(window.FindName("SoftwarePanel") is null && window.FindName("CategoryName") is null, "软件推荐和分类输入控件已移除");
        window.candidates = [];
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
        {
            var actual = SoftwareDiscovery.Read(timeout.Token, usage: MySoftware.ReadUsage(timeout.Token));
            File.WriteAllText(Path.Combine(output, "software-discovery.txt"), $"实际本机软件入口数量：{actual.Count}；Codex 标识匹配数量：{actual.Count(c => c.Shortcut.Contains("OpenAI.Codex", StringComparison.OrdinalIgnoreCase))}");
            var codex = actual.FirstOrDefault(c => c.Shortcut.Contains("OpenAI.Codex", StringComparison.OrdinalIgnoreCase));
            if (codex is not null)
            {
                var appIcon = new ShellIconConverter().Convert(codex.Shortcut, typeof(ImageSource), null!, System.Globalization.CultureInfo.CurrentCulture) as BitmapSource;
                Check(appIcon is not null && appIcon.IsFrozen, "本机 Codex 商店图标读取并冻结");
                var appIconEncoder = new PngBitmapEncoder();
                appIconEncoder.Frames.Add(BitmapFrame.Create(appIcon!));
                using var iconStream = File.Create(Path.Combine(output, "codex-icon.png"));
                appIconEncoder.Save(iconStream);
            }
        }
        var inputSurface = (System.Windows.Controls.Border)search.Template.FindName("Surface", search);
        Check(inputSurface.CornerRadius.TopLeft == 22, "旧配置默认 Google 风格");
        var originalEntries = store.Library.Entries.ToArray();
        store.Change(s => s.CustomMenuEnabled = true);
        window.SetTheme("Windows");
        foreach (var nav in new[] { new MenuCategory(new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"), "全部收藏"), new MenuCategory(new Guid("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"), "最近打开"), new MenuCategory(Guid.Empty, "常用文件夹"), new MenuCategory(Guid.NewGuid(), "常用软件") })
        {
            var icon = new CategoryIconConverter().Convert(nav, typeof(ImageSource), null!, System.Globalization.CultureInfo.CurrentCulture) as BitmapSource;
            Check(icon is not null && icon.IsFrozen && icon.PixelWidth == 40 && icon.PixelHeight == 40, "Figma 导航图标嵌入与双倍像素尺寸");
        }
        Check(new LibraryStore(Path.Combine(store.DirectoryPath, "library.json")).Library.Theme == "Windows", "Windows 风格保存重开");
        ((System.Windows.Controls.Button)window.FindName("ViewToggle")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        content.Measure(new Size(712, 604));
        content.Arrange(new Rect(0, 0, 712, 604));
        content.UpdateLayout();
        Check(inputSurface.CornerRadius.TopLeft == 4, "动态更新 Windows 输入框形状");
        var windowsBitmap = new RenderTargetBitmap(740, 660, 96, 96, PixelFormats.Pbgra32);
        windowsBitmap.Render(backdrop); windowsBitmap.Render(content);
        var windowsEncoder = new PngBitmapEncoder(); windowsEncoder.Frames.Add(BitmapFrame.Create(windowsBitmap));
        using (var stream = File.Create(Path.Combine(output, "menu-windows.png"))) windowsEncoder.Save(stream);
        navigation.SelectedItem = navigation.Items.OfType<MenuCategory>().Single(c => c.Name == "我的网站");
        content.UpdateLayout();
        var sitesBitmap = new RenderTargetBitmap(740, 660, 96, 96, PixelFormats.Pbgra32);
        sitesBitmap.Render(backdrop); sitesBitmap.Render(content);
        var sitesEncoder = new PngBitmapEncoder(); sitesEncoder.Frames.Add(BitmapFrame.Create(sitesBitmap));
        using (var stream = File.Create(Path.Combine(output, "menu-websites.png"))) sitesEncoder.Save(stream);
        window.computer = new([new("系统 (C:)", "C:\\", "可用 120 GB / 共 256 GB", 53), new("资料 (D:)", "D:\\", "可用 640 GB / 共 1 TB", 36), new("资料 (E:)", "E:\\", "可用 527 GB / 共 621 GB", 15), new("资料 (F:)", "F:\\", "可用 606 GB / 共 621 GB", 3), new("G:\\", "G:\\", "设备未就绪")],
            new[] { "系统和安全", "网络和 Internet", "硬件和声音", "程序", "用户账户", "外观和个性化", "时钟和区域" }.Select((title, index) => new ComputerItem(title, ComputerItems.ControlPanel + "\\" + new[] { 5, 3, 2, 8, 9, 1, 6 }[index])).ToList(), false);
        navigation.SelectedItem = navigation.Items.OfType<MenuCategory>().Single(c => c.Name == "我的电脑");
        content.UpdateLayout();
        Check(groupedList.Visibility == Visibility.Collapsed && ((System.Windows.Controls.ScrollViewer)window.FindName("ComputerScroll")).Visibility == Visibility.Visible, "我的电脑独立内容区切换");
        var computerScroll = (System.Windows.Controls.ScrollViewer)window.FindName("ComputerScroll");
        var computerPanel = (System.Windows.Controls.StackPanel)window.FindName("ComputerPanel");
        foreach (var theme in new[] { "Windows", "Google" })
        {
            if (store.Library.Theme != theme) window.SetTheme(theme);
            RenderLanguage(content, 724, 621, Path.Combine(output, theme == "Windows" ? "menu-computer.png" : "menu-computer-Google.png"));
            var categories = computerPanel.Children.OfType<System.Windows.Controls.Expander>().Single();
            var items = computerPanel.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>()
                .Append((System.Windows.Controls.Primitives.UniformGrid)categories.Content).SelectMany(g => g.Children.OfType<System.Windows.Controls.Button>()).ToList();
            Check(items.Count == 15 && items.All(b => b.BorderThickness == new Thickness(0)), "三组系统入口无常驻边框");
            requests.Clear();
            foreach (var button in items) button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            Check(requests.SequenceEqual(window.computer.Drives.Select(i => i.Target)
                .Concat([ComputerItems.RecycleBin, ComputerItems.Network, ComputerItems.ControlPanel])
                .Concat(window.computer.ControlPanel.Select(i => i.Target))) && store.Library.Launches.SequenceEqual(priorLaunches),
                "磁盘、回收站、网络和控制面板直接打开，不写入个人记录");
            Check(computerScroll.ExtentHeight <= computerScroll.ViewportHeight + 1, $"{theme} 默认尺寸五个磁盘与七个控制面板分类无需滚动：内容 {computerScroll.ExtentHeight}，可视 {computerScroll.ViewportHeight}");
            categories.IsExpanded = false;
            content.UpdateLayout();
            Check(categories.ActualHeight < 48, "控制面板分类可以折叠");
            categories.IsExpanded = true;
        }
        search.Text = "网络";
        Check(computerPanel.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().Single().Children.Count == 1, "我的电脑搜索隐藏空磁盘组");
        search.Text = "no-such-device";
        Check(computerPanel.Children.Count == 1 && computerPanel.Children[0] is System.Windows.Controls.TextBlock, "无搜索结果时隐藏所有分组");
        search.Clear();
        navigation.SelectedIndex = 0;
        window.SetTheme("Google");
        content.UpdateLayout();
        Check(inputSurface.CornerRadius.TopLeft == 22, "Google 胶囊输入框往返切换即时生效");
        Check(new LibraryStore(Path.Combine(store.DirectoryPath, "library.json")).Library.Theme == "Google"
            && store.Library.Entries.SequenceEqual(originalEntries) && store.Library.CustomMenuEnabled,
            "往返主题保存且收藏顺序与自定义接入不变");
        var futureTheme = Path.Combine(output, "future-theme.json");
        File.WriteAllText(futureTheme, "{\"SchemaVersion\":2,\"Theme\":\"future\"}");
        Check(new LibraryStore(futureTheme).Library.Theme == "Google", "未知主题回退默认风格");
        // 生命周期检查不启用系统接入，也不发送键盘或鼠标输入。
        store.Change(s => { s.CustomMenuEnabled = false; });
        VerifyLocalization(output);
        VerifyCompactThemes(output);
        var resident = new MainWindow(store);
        var closed = false;
        resident.Closed += (_, _) => closed = true;
        resident.Show();
        resident.WindowState = WindowState.Minimized;
        resident.ShowMenu(null);
        Check(resident.IsVisible && resident.WindowState == WindowState.Normal, "显示入口恢复最小化窗口");
        Check(resident.Topmost, "未接入时通过图标打开也保留菜单浮层");
        resident.Topmost = true;
        resident.Close();
        Check(!closed && !resident.IsVisible && !resident.Topmost, "关闭窗口收起到后台并解除浮层");
        resident.RequestExit("smoke");
        Check(closed, "显式退出结束窗口");
        File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: 中英文及系统语言解析、即时切换、设置保存与英文双主题布局；截屏选区移动缩放、彩色标注、画笔文字马赛克及 PNG 导出；Win10/11 试用版本策略、传统 Start 窗口定位与隐藏/越界过滤；更新版本选择、下载完整性、取消和失败清理；我的电脑视图及搜索； 添加、去重、分类排序、持久化、源文件保留、配置恢复、未知版本保护、写入失败回退、软件发现过滤、推荐偏好、schema 迁移、最近记录次数/关闭/上限、删除分类保留收藏、Win 组合键模型、电源参数、WPF 默认/图标/紧凑布局及关键控件边界、Windows/Google 即时往返切换、主题保存重开与未知值回退。\n真实鼠标拖放仍待人工验收；开始入口实机验证另见 input-result.txt。");
        window.Close();
    }

    private static void Check(bool value, string label)
    {
        if (!value) throw new InvalidOperationException(label);
    }
    private static void VerifySoftwareDiscovery(string fixture)
    {
        var folder = Path.Combine(fixture, "shortcuts");
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "示例软件", "重复软件", "卸载工具", "失效软件", "文档" })
        {
            var target = name == "失效软件" ? Path.Combine(fixture, "missing.exe")
                : name == "文档" ? Path.Combine(fixture, "中文 文档.txt") : Environment.ProcessPath!;
            ShellShortcut.CreateFixture(Path.Combine(folder, name + ".lnk"), target);
        }
        var result = SoftwareDiscovery.Read(CancellationToken.None, [folder]);
        Check(result.Count == 1 && File.Exists(result[0].Shortcut), "软件发现过滤与按目标去重");
        var shortcut = Path.Combine(folder, "示例软件.lnk");
        var targetBefore = ShellShortcut.ReadTarget(shortcut);
        var shortcutIcon = new ShellIconConverter().Convert(shortcut, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture);
        Check(shortcutIcon is ImageSource && ShellShortcut.ReadTarget(shortcut) == targetBefore,
            "快捷方式读取原始图标且不改变启动目标");
        var portable = Path.Combine(fixture, "PortableCad.exe");
        var installer = Path.Combine(fixture, "Cad-installer.exe");
        File.Copy(Environment.ProcessPath!, portable);
        File.Copy(Environment.ProcessPath!, installer);
        var evidence = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [portable] = 121, [targetBefore] = 12, [installer] = 10,
            [Path.Combine(fixture, "missing.exe")] = 20, [@"\\invalid-host\share\Cad.exe"] = 200,
            ["relative.exe"] = 50, [Path.Combine(fixture, "中文 文档.txt")] = 50
        };
        var used = SoftwareDiscovery.Read(CancellationToken.None, [folder], evidence);
        Check(used.Count == 2 && used.Single(c => c.Executable == portable).Shortcut == portable
            && used.Single(c => c.Executable == targetBefore).Shortcut.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase),
            "无快捷方式的已使用程序补充、已有快捷方式保留，排除安装器、网络、无效与非程序入口");
        var ranked = MySoftware.Build([], used, [], evidence, new HashSet<string>());
        Check(ranked.Count == 2 && ranked[0].Target == portable, "补充程序按真实活动排序并可由精确 exe 路径启动");
        Check(SoftwareDiscovery.Read(CancellationToken.None, [folder], new Dictionary<string, int> { [portable] = 0 }).Count == 1,
            "无活动程序不自动补充");

        var registered = new SoftwareCandidate[]
        {
            new("Office shortcut", shortcut, targetBefore, "Office.Main"),
            new("Office alternate executable", portable, portable, RegisteredIds: ["Office.Main"]),
            new("Suite launcher", "suite.exe", "suite.exe", RegisteredIds: ["Suite.Writer", "Suite.Calc"]),
            new("Web app A", "a.lnk", "browser_proxy.exe", "Browser.AppA"),
            new("Web app B", "b.lnk", "browser_proxy.exe", "Browser.AppB")
        };
        var registeredUsage = new Dictionary<string, int> { ["Office.Main"] = 10, ["Suite.Calc"] = 20, ["Browser.AppA"] = 8, ["Browser.AppB"] = 7 };
        var discovered = MySoftware.Build([], registered, [], registeredUsage, new HashSet<string>());
        Check(discovered.Select(entry => entry.Target).SequenceEqual(new[] { "suite.exe", shortcut, "a.lnk", "b.lnk" }),
            "注册应用标识参与排名，保留原快捷方式并区分共用启动程序的应用");
        Check(MySoftware.Build([], registered, [], registeredUsage, new HashSet<string> { portable }).All(entry => entry.Target != shortcut),
            "已隐藏的程序仍按已确认的同一应用标识排除");
        var systemApp = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var normalized = MySoftware.NormalizeUsage(new Dictionary<string, int>
        {
            [@"{1ac14e77-02e7-4e5d-b744-2eb1ae5198b7}\cmd.exe"] = 51, [systemApp] = 2
        });
        Check(normalized.Count == 1 && normalized[systemApp] == 51, "旧缓存系统目录标识与完整路径合并且不累加");
        var notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        const string package = @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var editors = new SoftwareCandidate[] { new("记事本", notepad, notepad), new("记事本", package),
            new("记事本", @"D:\Other\notepad.exe", @"D:\Other\notepad.exe") };
        var editorCounts = new Dictionary<string, int> { [notepad] = 40, [package[17..]] = 30, [editors[2].Shortcut] = 10 };
        Check(MySoftware.Build([], editors, [], editorCounts, new HashSet<string>()).Select(e => e.Target)
            .SequenceEqual(new[] { package, editors[2].Shortcut }), "系统与商店记事本去重，保留其他同名程序");
        Check(MySoftware.Build([], editors[..1], [], editorCounts, new HashSet<string>()).Single().Target == notepad,
            "未安装商店记事本时保留原生记事本");
        var desktopApp = new SoftwareCandidate("示例", "sample.lnk", @"C:\Test\示例.exe");
        var switches = new Dictionary<string, int> { ["electron.app.示例"] = 14 };
        var rankedApp = MySoftware.Build([], [desktopApp], [new("sample.lnk", "示例", DateTimeOffset.Now, 2)], switches, new HashSet<string>()).Single();
        Check(rankedApp.Activity!.Contains("14") && rankedApp.Activity.Contains("iStart"), "切换与启动计数分开显示");
        Check(MySoftware.Build([], [desktopApp, desktopApp with { Executable = @"D:\Test\示例.exe" }], [], switches, new HashSet<string>()).Count == 0,
            "同名不同路径不推断 Electron 软件记录");
        var cached = SoftwareDiscovery.Read(CancellationToken.None, [], evidence, [new("旧标题", portable, portable)]);
        Check(cached.Single(a => a.Executable == portable).Title == "旧标题", "直接程序入口保留缓存名称");
    }
}
