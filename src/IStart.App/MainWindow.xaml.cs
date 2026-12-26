using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace IStart;

public partial class MainWindow : Window
{
    private readonly LibraryStore store;
    internal Func<ProcessStartInfo, Process?> StartEntry { get; init; } = Process.Start;
    private (MenuEntry Entry, Point Point)? appClick;
    internal UpdateService Updates { get; }
    private bool ready;
    internal List<SoftwareCandidate> candidates = [];
    internal Dictionary<string, int> softwareUsage = new(StringComparer.OrdinalIgnoreCase);
    private EntryGroups applicationGroups = new();
    private bool softwareView => !recentView && !folderView && !websiteView && !computerView;
    private CancellationTokenSource? discovery;
    private Task<bool>? discoveryTask;
    private Task<(List<SoftwareCandidate> Apps, Dictionary<string, int> Usage)>? softwareRead;
    private long softwareRefreshedAt;
    private bool recentView;
    private bool folderView;
    private List<LaunchRecord> windowsRecent = [];
    private List<LaunchRecord> recentFolders = [];
    private readonly HashSet<string> hiddenFolders = new(StringComparer.OrdinalIgnoreCase);
    private bool readingRecent;
    private Task<(List<LaunchRecord> Files, List<LaunchRecord> Folders, int Failures)>? recentRead;
    private int recentReadFailures;
    private static readonly Guid AllCategory = new("ffffffff-ffff-ffff-ffff-ffffffffffff");
    private static readonly Guid RecentCategory = new("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid FoldersCategory = new("dddddddd-dddd-dddd-dddd-dddddddddddd");
    public MainWindow(LibraryStore store, bool enableShell = true) : this(store, enableShell, null) { }
    internal MainWindow(LibraryStore store, bool enableShell, Func<CancellationToken, Task<AppRelease?>>? checkUpdates,
        Func<Task>? refreshActivity = null)
    {
        this.store = store;
        this.refreshActivity = refreshActivity;
        activityCache = new(store.DirectoryPath);
        var savedActivity = activityCache.Load();
        if (savedActivity is not null)
        {
            attemptedActivitySlot = savedActivity.AttemptedSlot <= DateTime.Now ? savedActivity.AttemptedSlot : null;
            RestoreActivity(savedActivity);
        }
        Updates = new UpdateService(store, () => UpdateInstallation.IsInstalled && !App.IsSessionEnding && !exitRequested
            && !capturing && !IsVisible && OwnedWindows.Count == 0 && UpdateInstallation.IsIdle(), checkUpdates);
        readWebsiteSources = enableShell;
        Appearance.Apply(store.Library.Theme);
        L.Apply(store.Library.Language);
        InitializeComponent();
        RefreshActivityTimestamp();
        InitializeWindowMessages();
        ApplyThemeLayout();
        Updates.Changed += RefreshUpdateIndicators;
        ready = true;
        ApplyView();
        RefreshCategories();
        refreshTimer.Tick += async (_, _) => await RefreshVisibleContent();
        EntryList.SizeChanged += (_, _) => { if (folderView) QueueMenuRefresh(false); };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) { appClick = null; PauseMenuRefresh(); Topmost = false; activatingMenu = false; presentation++; }
        };
        if (store.Recovered) StatusText.Text = L.T("主配置损坏，已读取上一份配置。请核对收藏后再修改。");
        Closed += (_, _) => { menuClosed = true; PauseMenuRefresh(); discovery?.Cancel(); Updates.Dispose(); };
        if (enableShell) Loaded += (_, _) => { if (UpdateInstallation.IsInstalled) Updates.Start(); };
        activityTimer.Tick += async (_, _) => await RefreshScheduledActivity(DateTime.Now);
        if (enableShell) Loaded += (_, _) =>
        {
            activityTimer.Start();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                async () => await RefreshScheduledActivity(DateTime.Now));
        };
        Closed += (_, _) => activityTimer.Stop();
        if (enableShell) InitializeShell();
    }

    private void RefreshUpdateIndicators()
    {
        if (!Dispatcher.CheckAccess()) { if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(RefreshUpdateIndicators); return; }
        SettingsUpdateBadge.Visibility = Updates.HasUpdate ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.ToolTip = Updates.Release is { } release ? L.F("发现新版 {0}，进入设置查看更新内容。", release.Version) : L.T("设置");
        System.Windows.Automation.AutomationProperties.SetHelpText(SettingsButton, SettingsButton.ToolTip.ToString());
    }

    internal Task<bool> DiscoverSoftware()
    {
        if (discoveryTask is { IsCompleted: false }) return discoveryTask;
        if (softwareRefreshedAt != 0 && Environment.TickCount64 - softwareRefreshedAt < 30000) return Task.FromResult(true);
        return discoveryTask = ReadSoftware();
    }
    private async Task<bool> ReadSoftware()
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var current = new CancellationTokenSource(TimeSpan.FromSeconds(activityRefreshing ? 30 : 5));
        discovery = current;
        var token = current.Token;
        var revision = activityRevision;
        try
        {
            if (softwareRead?.IsCompleted == true) softwareRead = null;
            var previous = candidates.ToArray();
            softwareRead ??= Task.Run(() =>
            {
                var usage = MySoftware.ReadUsage(token);
                return (Apps: SoftwareDiscovery.Read(token, usage: usage, previous: previous), Usage: usage);
            }, token);
            var result = await softwareRead.WaitAsync(token);
            if (discovery != current || revision != activityRevision) return false;
            if (candidates.Count > 0 && (result.Apps.Count == 0 || softwareUsage.Count > 0 && result.Usage.Count == 0))
                return false;
            candidates = result.Apps;
            softwareUsage = result.Usage;
            applicationGroups = new();
            softwareRefreshedAt = Environment.TickCount64;
            RuntimeLog.Write($"software-refresh count={candidates.Count} elapsedMs={started.ElapsedMilliseconds}");
            return true;
        }
        catch (OperationCanceledException)
        {
            RuntimeLog.Write($"software-refresh cancelled elapsedMs={started.ElapsedMilliseconds} retained={candidates.Count}");
            if (discovery == current) StatusText.Text = L.T("更新未完成，继续显示上次保存的内容。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { if (discovery == current) StatusText.Text = L.T("暂时无法读取软件使用记录，已添加的软件仍可使用。"); }
        finally
        {
            if (softwareRead?.IsCompleted == true) softwareRead = null;
            if (discovery == current) discovery = null;
            current.Dispose();
        }
        return false;
    }
    private void RefreshCategories()
    {
        var selected = (CategoryList.SelectedItem as MenuCategory)?.Id ?? AllCategory;
        CategoryList.ItemsSource = new[] { new MenuCategory(AllCategory, L.T("我的软件")), new(RecentCategory, L.T("最近打开")), new(FoldersCategory, L.T("常用文件夹")), new(WebsitesCategory, L.T("我的网站")), new(ComputerCategory, L.T("我的电脑")) };
        CategoryList.SelectedItem = CategoryList.Items.OfType<MenuCategory>().FirstOrDefault(c => c.Id == selected);
    }
    private void RefreshEntries()
    {
        if (!ready) return;
        entriesRevision++;
        if (computerView) { RenderComputer(); return; }
        ApplyEntries(CaptureEntryReader(false)());
    }
    private void ApplyEntries(List<MenuEntry> entries)
    {
        var keyword = SearchBox.Text.Trim();
        UpdateWebsiteIcons(entries);
        // Suggestions receive fresh IDs when ranked. Keep existing controls when only those IDs changed.
        var previous = EntryList.Items.OfType<MenuEntry>().ToArray();
        var pinned = store.Library.Entries.Select(e => e.Id).ToHashSet();
        if (previous.Length != entries.Count || previous.Where((old, index) =>
            !old.Target.Equals(entries[index].Target, StringComparison.OrdinalIgnoreCase)
            || old.Title != entries[index].Title || old.CategoryId != entries[index].CategoryId || old.Activity != entries[index].Activity
            || pinned.Contains(entries[index].Id) && old.Id != entries[index].Id).Any())
        {
            var selected = (EntryList.SelectedItem as MenuEntry)?.Target;
            var scroll = FindEntryScroll(EntryList);
            var offset = scroll?.VerticalOffset ?? 0;
            EntryList.ItemsSource = new System.Windows.Data.ListCollectionView(entries);
            EntryList.SelectedItem = entries.FirstOrDefault(e => e.Target.Equals(selected, StringComparison.OrdinalIgnoreCase));
            scroll?.ScrollToVerticalOffset(offset);
        }
        ApplyView();
        ActivitySortButton.ToolTip = folderView ? store.Library.FoldersRecentFirst ? L.T("最近打开 · 切换常用") : L.T("常用文件夹 · 切换最近")
            : store.Library.WebsitesRecentFirst ? L.T("最近打开 · 切换常用") : L.T("常用网站 · 切换最近");
        if (recentView) SearchStatus.Text = EntryList.Items.Count == 0 ? L.T("暂无有效记录。仅显示软件或 Windows 已保存、且仍存在的本机文件。") : L.T("合并 Windows、软件历史与 iStart 记录；外部历史时间为近似排序。");
        else SearchStatus.Text = websiteView ? !store.Library.ShowBrowserHistory ? L.T("浏览器历史已关闭；仅显示通过 iStart 打开的网站。")
            : websiteHistory.FailedProfiles > 0 ? L.T("更新未完成，继续显示上次保存的内容。")
            : store.Library.WebsitesRecentFirst ? L.T("Chrome 与 Edge 合并，按最后打开时间排序；同域名显示一项。") : L.T("Chrome 与 Edge 合并，按累计访问次数排序；同域名显示一项。")
            : folderView ? store.Library.FoldersRecentFirst ? L.T("按文件夹最近打开时间排序；外部历史时间可能近似。")
            : L.T("按文件夹打开次数和近期文件活动排序；无完整系统频率统计。")
            : L.T("常用软件显示前 30 个。搜索可查找其他软件，悬停查看使用记录。");
        if (softwareView && entries.Count == 0 && keyword.Length == 0) SearchStatus.Text = L.T("暂无可用软件活动记录；可以搜索或添加常用软件。");
        if ((recentView || folderView) && store.Library.ShowWindowsRecentDocuments && recentReadFailures > 0)
            SearchStatus.Text = L.T("更新未完成，继续显示上次保存的内容。");
    }
    private async Task<bool> RefreshRecentDocuments()
    {
        if (readingRecent) return false;
        if (!store.Library.ShowWindowsRecentDocuments) return true;
        readingRecent = true;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(activityRefreshing ? 30 : 5));
        var token = timeout.Token;
        var revision = activityRevision;
        try
        {
            if (recentRead is { IsFaulted: true } or { IsCanceled: true }) recentRead = null;
            recentRead ??= Task.Run(() =>
            {
                var failures = 0;
                var files = RecentDocuments.Read(token, failed: () => failures++);
                var folders = RecentDocuments.ReadSources(token, [() => FrequentFolders.Read(token)], () => failures++);
                return (Files: files, Folders: folders, Failures: failures);
            }, token);
            var records = await recentRead.WaitAsync(token);
            if (!store.Library.ShowWindowsRecentDocuments || revision != activityRevision) return false;
            if ((records.Failures > 0 || records.Files.Count + records.Folders.Count == 0)
                && windowsRecent.Count + recentFolders.Count > 0) return false;
            windowsRecent = records.Files;
            recentFolders = records.Folders;
            recentReadFailures = records.Failures;
            return true;
        }
        catch (OperationCanceledException) { if (recentView) SearchStatus.Text = L.T("Windows 最近文档读取超时；iStart 打开记录仍可使用。"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (recentView) SearchStatus.Text = L.T("暂时无法读取 Windows 最近文档；iStart 打开记录仍可使用。"); }
        finally { readingRecent = false; if (recentRead?.IsCompleted == true) recentRead = null; }
        return false;
    }
    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        RefreshEntries();
        var searching = SearchBox.Text.Trim().Length > 0;
        SectionTitle.Text = searching ? recentView ? L.T("最近记录搜索结果") : L.T("搜索结果") : (CategoryList.SelectedItem as MenuCategory)?.Name ?? L.T("我的软件");
        if (softwareView && searching && EntryList.Items.Count == 0) SearchStatus.Text = L.T("没有匹配的软件。");
    }
    private void CategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryList.SelectedItem is not MenuCategory category) return;
        computerView = category.Id == ComputerCategory;
        recentView = category.Id == RecentCategory;
        websiteView = category.Id == WebsitesCategory;
        folderView = category.Id == FoldersCategory;
        SectionTitle.Text = category.Name;
        AddFileButton.ToolTip = softwareView ? L.T("添加常用软件") : L.T("打开文件");
        AddFileButton.Visibility = folderView || websiteView || computerView ? Visibility.Collapsed : Visibility.Visible;
        AddFolderButton.Visibility = folderView ? Visibility.Visible : Visibility.Collapsed;
        ActivitySortButton.Visibility = websiteView || folderView ? Visibility.Visible : Visibility.Collapsed;
        ViewToggle.Visibility = websiteView || computerView ? Visibility.Collapsed : Visibility.Visible;
        EntryList.Visibility = computerView ? Visibility.Collapsed : Visibility.Visible;
        ComputerScroll.Visibility = computerView ? Visibility.Visible : Visibility.Collapsed;
        EntryCount.Visibility = computerView ? Visibility.Collapsed : Visibility.Visible;
        RefreshEntries();
        ApplyView();
        QueueMenuRefresh(true);
    }
    private void Perform(Action action, string success)
    {
        try { action(); RefreshEntries(); StatusText.Text = L.T(success); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { StatusText.Text = L.T("操作未完成，请检查目标或配置文件权限。原文件未被移动。"); }
    }
    private void AddFile(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = softwareView ? L.T("添加常用软件") : L.T("打开文件"), Filter = softwareView ? L.T("软件|*.exe;*.lnk;*.appref-ms|全部文件|*.*") : L.T("全部文件|*.*") };
        if (dialog.ShowDialog(this) == true)
        {
            if (softwareView) AddPaths(dialog.FileNames, Guid.Empty, null);
            else foreach (var file in dialog.FileNames) OpenTarget(file);
        }
    }
    private void AddPaths(string[] paths, Guid category, Guid? before)
    {
        var groups = new EntryGroups();
        var accepted = paths.Where(path => folderView ? Directory.Exists(path)
            : !softwareView || groups.IsApplication(new(Guid.Empty, path, "", Guid.Empty))).ToArray();
        if (accepted.Length == 0) { StatusText.Text = folderView ? L.T("请拖入文件夹。") : L.T("请拖入软件或应用快捷方式。"); return; }
        Perform(() => store.AddPaths(accepted, category, before), L.T("入口已添加；当前列表按使用活动排序。"));
        if (recentView) CategoryList.SelectedIndex = 0;
    }
    private static T? ItemAt<T>(ItemsControl list, object source) where T : class
    {
        var element = source as DependencyObject;
        while (element is not null)
        {
            if (element is ListBoxItem item && ItemsControl.ItemsControlFromItemContainer(item) == list) return item.DataContext as T;
            element = ParentOf(element);
        }
        return null;
    }
    private static bool IsButton(object source)
    {
        var element = source as DependencyObject;
        while (element is not null)
        {
            if (element is Button) return true;
            element = ParentOf(element);
        }
        return false;
    }
    private static DependencyObject? ParentOf(DependencyObject element) => element is FrameworkContentElement content
        ? content.Parent : VisualTreeHelper.GetParent(element);
    private void EntryDragOver(object sender, DragEventArgs e)
    {
        e.Effects = !recentView && !websiteView && !computerView && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }
    private void EntryDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!recentView && !websiteView && !computerView && e.Data.GetDataPresent(DataFormats.FileDrop)) AddPaths((string[])e.Data.GetData(DataFormats.FileDrop), Guid.Empty, null);
    }
    private void RemoveEntry(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Guid id }) RemoveById(id);
        e.Handled = true;
    }
    private void BeginAppClick(object sender, MouseButtonEventArgs e)
    {
        appClick = softwareView && e.ClickCount == 1 && !IsButton(e.OriginalSource)
            && ItemAt<MenuEntry>(EntryList, e.OriginalSource) is { } entry ? (entry, e.GetPosition(EntryList)) : null;
    }
    private void EndAppClick(object sender, MouseButtonEventArgs e)
    {
        var pressed = appClick;
        appClick = null;
        if (!softwareView || pressed is not { } start) return;
        var point = e.GetPosition(EntryList);
        if (Math.Abs(point.X - start.Point.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(point.Y - start.Point.Y) >= SystemParameters.MinimumVerticalDragDistance
            || EntryList.InputHitTest(point) is not { } hit || IsButton(hit)
            || !ReferenceEquals(start.Entry, ItemAt<MenuEntry>(EntryList, hit))) return;
        OpenEntry(start.Entry);
    }
    private void OpenSelected(object sender, MouseButtonEventArgs e)
    {
        if (softwareView || e.ChangedButton != MouseButton.Left || IsButton(e.OriginalSource)) return;
        var entry = ItemAt<MenuEntry>(EntryList, e.OriginalSource);
        if (entry is not null) OpenEntry(entry);
    }
    internal void OpenEntry(MenuEntry entry)
    {
        if (!websiteView && !entry.Target.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase)
            && !File.Exists(entry.Target) && !Directory.Exists(entry.Target))
        {
            StatusText.Text = L.T("目标已移动、删除或暂时离线，可右键重新定位，或移除此入口。");
            return;
        }
        OpenTarget(entry.Target, entry.Title);
    }
    private void OpenTarget(string target, string? title = null, bool recordLaunch = true)
    {
        try
        {
            // ShellExecute can activate an existing app without returning a process handle.
            using var process = StartEntry(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            var code = ex is System.ComponentModel.Win32Exception error ? error.NativeErrorCode : ex.HResult;
            var shellApp = target.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase);
            RuntimeLog.Write($"entry-open-failed shellApp={shellApp} error={code}");
            StatusText.Text = code == 5 || ex is UnauthorizedAccessException
                ? L.T("Windows 拒绝了启动请求。请检查应用权限或联系管理员。")
                : recordLaunch ? L.T("Windows 未能打开此入口，请检查文件关联或目标是否可用。")
                : L.T("Windows 暂时无法打开此项目，请检查设备或系统策略。");
            return;
        }
        StatusText.Text = L.T("已交给 Windows 打开。");
        if (!recordLaunch) return;
        try { store.RecordLaunch(target, title ?? Path.GetFileName(target)); RefreshEntries(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        { StatusText.Text = L.T("已打开，但本次启动记录暂时无法保存。"); }
    }
    private void OpenNative(object sender, RoutedEventArgs e)
    {
        Hide();
        Dispatcher.BeginInvoke(() =>
        {
            try { NativeMenu.Open(); }
            catch (System.ComponentModel.Win32Exception) { Show(); StatusText.Text = L.T("Windows 暂未响应，请直接点击开始按钮或切回原生模式。"); }
        });
    }
    private void Exit(object sender, RoutedEventArgs e) => RequestExit("menu");
}
