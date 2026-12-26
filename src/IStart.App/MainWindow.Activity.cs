using System.IO;
using System.Windows.Threading;

namespace IStart;

public partial class MainWindow
{
    private readonly ActivityCache activityCache;
    private readonly DispatcherTimer activityTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) };
    private DateTime? attemptedActivitySlot;
    private DateTimeOffset? activityRefreshedAt;
    private bool activityRefreshing, activityBootstrapped;
    private int activityRevision;

    private void RestoreActivity(ActivitySnapshot snapshot)
    {
        activityRefreshedAt = snapshot.LastRefreshedAt;
        candidates = snapshot.Apps;
        softwareUsage = MySoftware.NormalizeUsage(snapshot.Usage);
        windowsRecent = store.Library.ShowWindowsRecentDocuments ? snapshot.Files : [];
        recentFolders = store.Library.ShowWindowsRecentDocuments ? snapshot.Folders : [];
        websiteHistory = store.Library.ShowBrowserHistory ? snapshot.Websites : new([], 0, 0);
        applicationGroups = new();
    }

    private ActivitySnapshot CaptureActivity() => new()
    {
        AttemptedSlot = attemptedActivitySlot,
        LastRefreshedAt = activityRefreshedAt,
        Apps = candidates,
        Usage = softwareUsage,
        Files = store.Library.ShowWindowsRecentDocuments ? windowsRecent : [],
        Folders = store.Library.ShowWindowsRecentDocuments ? recentFolders : [],
        Websites = store.Library.ShowBrowserHistory ? websiteHistory : new([], 0, 0)
    };

    internal async Task RefreshScheduledActivity(DateTime now, Func<Task<bool[]>>? read = null)
    {
        if (menuClosed || activityRefreshing) return;
        var slot = ActivityCache.LatestSlot(now);
        var bootstrap = !activityBootstrapped && candidates.Count == 0;
        if (!bootstrap && attemptedActivitySlot >= slot) return;
        activityBootstrapped = true;
        activityRefreshing = true;
        var revision = activityRevision;
        var previous = CaptureActivity();
        attemptedActivitySlot = slot;
        try
        {
            // These readers share unfinished work and retain their last successful data on failure.
            var completed = read is null
                ? await Task.WhenAll(DiscoverSoftware(), RefreshRecentDocuments(), RefreshWebsiteHistory())
                : await read();
            if (menuClosed || revision != activityRevision) return;
            var snapshot = CaptureActivity();
            if (completed.All(ok => ok)) snapshot.LastRefreshedAt = DateTimeOffset.Now;
            activityCache.Save(snapshot);
            if (completed is [_, _, true]) siteIcons.RetryMissing();
            activityRefreshedAt = snapshot.LastRefreshedAt;
            RuntimeLog.Write($"activity-cache saved apps={candidates.Count} files={windowsRecent.Count} folders={recentFolders.Count} partial={completed.Any(ok => !ok)}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException
            or System.Runtime.InteropServices.COMException or System.Security.SecurityException)
        {
            if (revision == activityRevision) RestoreActivity(previous);
            RuntimeLog.Write("activity-cache-retained " + ex.GetType().Name);
        }
        finally
        {
            try
            {
                if (!menuClosed && !computerView)
                {
                    var viewRevision = entriesRevision;
                    var reader = CaptureEntryReader(true);
                    var entries = await Task.Run(reader);
                    if (!menuClosed && !computerView && viewRevision == entriesRevision) ApplyEntries(entries);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            { RuntimeLog.Write("activity-view-retained " + ex.GetType().Name); }
            finally { activityRefreshing = false; RefreshActivityTimestamp(); }
        }
    }

    private void RefreshActivityTimestamp()
    {
        ActivityRefreshTime.Text = activityRefreshedAt is { } time
            ? L.F("上次刷新：{0:MM-dd HH:mm}", time.LocalDateTime)
            : L.T("上次刷新：尚未记录");
        ActivityRefreshTime.ToolTip = (activityRefreshedAt is { } refreshed
            ? L.F("上次完整刷新：{0:yyyy-MM-dd HH:mm:ss}", refreshed.LocalDateTime) + "\n" : "")
            + L.T("软件、文件、文件夹和网站记录每天按本机时间 12:30、18:00 更新；部分或失败更新不改写此时间。");
    }

    private void ResetActivityCache(bool clearSoftware)
    {
        activityRevision++;
        if (clearSoftware || !store.Library.ShowBrowserHistory) siteIcons.Clear(EntryList.Resources);
        activityCache.Clear();
        if (clearSoftware) { candidates = []; softwareUsage = new(StringComparer.OrdinalIgnoreCase); activityRefreshedAt = null; }
        if (clearSoftware || !store.Library.ShowWindowsRecentDocuments) { windowsRecent = []; recentFolders = []; }
        if (clearSoftware || !store.Library.ShowBrowserHistory) websiteHistory = new([], 0, 0);
        activityCache.Save(CaptureActivity());
        RefreshActivityTimestamp();
    }
}
