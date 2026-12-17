using System.IO;
using Microsoft.Win32;

namespace IStart;

internal static class MySoftware
{
    private static string ExpandFolder(string name)
    {
        if (name.Length < 40 || name[0] != '{' || name[38] != '\\') return name;
        var folder = name[..38].ToUpperInvariant() switch
        {
            "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}" => Environment.SpecialFolder.ProgramFilesX86,
            "{6D809377-6AF0-444B-8957-A3773F02200E}" => Environment.SpecialFolder.ProgramFiles,
            "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}" => Environment.SpecialFolder.System,
            "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}" => Environment.SpecialFolder.SystemX86,
            "{F38BF404-1D43-42F2-9305-67DE0B28FC23}" => Environment.SpecialFolder.Windows,
            _ => (Environment.SpecialFolder?)null
        };
        var root = folder.HasValue ? Environment.GetFolderPath(folder.Value) : "";
        return root.Length == 0 ? name : root + name[38..];
    }

    internal static Dictionary<string, int> NormalizeUsage(IEnumerable<KeyValuePair<string, int>> counts)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, count) in counts)
        {
            var identity = ExpandFolder(name);
            result[identity] = Math.Max(count, result.GetValueOrDefault(identity));
        }
        return result;
    }

    internal static Dictionary<string, int> ReadUsage(CancellationToken token)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched");
            if (key is null) return result;
            foreach (var name in key.GetValueNames().Take(2048))
            {
                token.ThrowIfCancellationRequested();
                if (key.GetValue(name) is not int count || count <= 0) continue;
                result[name] = count;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        return NormalizeUsage(result);
    }

    internal static List<MenuEntry> Build(IEnumerable<MenuEntry> pinned, IEnumerable<SoftwareCandidate> candidates,
        IEnumerable<LaunchRecord> launches, IReadOnlyDictionary<string, int> usage, ISet<string> hidden, string query = "", EntryGroups? groups = null)
    {
        var apps = candidates.ToList();
        MergeNotepadAliases(apps);
        var byIdentity = apps.ToLookup(app => app.Identity, StringComparer.OrdinalIgnoreCase);
        // Only match the conventional Electron ID when both names agree on one executable.
        var electron = apps.Where(a => a.AppId is null && a.Executable is not null && a.Title.Equals(
                Path.GetFileNameWithoutExtension(a.Executable), StringComparison.OrdinalIgnoreCase))
            .ToLookup(a => "electron.app." + a.Title, StringComparer.OrdinalIgnoreCase);
        groups ??= new EntryGroups();
        var records = launches.ToDictionary(r => r.Target, StringComparer.OrdinalIgnoreCase);
        var choices = new Dictionary<string, (SoftwareCandidate App, MenuEntry Entry, bool Pinned)>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in byIdentity)
        {
            var app = group.FirstOrDefault(c => c.AppId is not null) ?? group.First();
            choices.Add(group.Key, (app, new(Guid.NewGuid(), app.Shortcut, app.Title, Guid.Empty), false));
        }
        foreach (var entry in pinned.Where(groups.IsApplication).Where(e => e.Target.StartsWith("shell:AppsFolder\\", StringComparison.Ordinal) || File.Exists(e.Target)))
        {
            var app = apps.FirstOrDefault(c => c.Shortcut.Equals(entry.Target, StringComparison.OrdinalIgnoreCase))
                ?? apps.FirstOrDefault(c => c.Executable?.Equals(entry.Target, StringComparison.OrdinalIgnoreCase) == true)
                ?? new(entry.Title, entry.Target, entry.Target);
            choices[app.Identity] = (app, entry, true);
        }
        var ranked = choices.Values.Select(item =>
        {
            var alternatives = byIdentity[item.App.Identity].DefaultIfEmpty(item.App).ToArray();
            var paths = alternatives.SelectMany(app => new[] { app.Shortcut, app.Executable }).OfType<string>().Append(item.Entry.Target)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var ids = alternatives.SelectMany(app => (app.RegisteredIds ?? []).Append(app.AppId)
                .Append(app.Shortcut.StartsWith("shell:AppsFolder\\", StringComparison.Ordinal) ? app.Shortcut[17..] : null)).OfType<string>().ToArray();
            var system = paths.Concat(ids).Select(id => usage.GetValueOrDefault(id)).DefaultIfEmpty().Max();
            var electronId = "electron.app." + item.App.Title;
            if (usage.TryGetValue(electronId, out var switches) && electron[electronId].Count() == 1
                && electron[electronId].First().Identity == item.App.Identity)
                system = Math.Max(system, switches);
            var own = paths.Select(path => records.GetValueOrDefault(path)).OfType<LaunchRecord>().ToArray();
            var launched = (int)Math.Min(int.MaxValue, own.Sum(r => (long)r.Count));
            var matches = query.Length == 0 || paths.Concat(ids).Concat(alternatives.Select(a => a.Title)).Append(item.Entry.Title)
                .Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase));
            return (item.Entry, item.Pinned, Matches: matches, Hidden: paths.Any(hidden.Contains), System: system, Own: launched, Count: Math.Max(system, launched),
                Latest: own.Select(r => r.OpenedAt).DefaultIfEmpty().Max());
        });
        return ranked.Where(item => !item.Hidden && item.Matches && (query.Length > 0 || item.Pinned || item.Count > 0))
            .OrderByDescending(item => item.Count).ThenByDescending(item => item.Latest)
            .ThenBy(item => item.Entry.Title, StringComparer.CurrentCultureIgnoreCase).Take(30)
            .Select(item => item.Entry with { Activity = Describe(item.System, item.Own, item.Latest) }).ToList();
    }

    private static void MergeNotepadAliases(List<SoftwareCandidate> apps)
    {
        const string package = @"shell:AppsFolder\Microsoft.WindowsNotepad_8wekyb3d8bbwe!App";
        var packaged = apps.FindIndex(a => a.Shortcut.Equals(package, StringComparison.OrdinalIgnoreCase));
        if (packaged < 0) return;
        var system = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        var packageRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WindowsApps\Microsoft.WindowsNotepad_");
        for (var i = 0; i < apps.Count; i++)
        {
            if (apps[i].Executable is not string path || !Path.GetFileName(path).Equals("notepad.exe", StringComparison.OrdinalIgnoreCase)) continue;
            if (path.Equals(system, StringComparison.OrdinalIgnoreCase) || path.Equals(windows, StringComparison.OrdinalIgnoreCase)
                || path.StartsWith(packageRoot, StringComparison.OrdinalIgnoreCase) && path.EndsWith(@"__8wekyb3d8bbwe\Notepad\Notepad.exe", StringComparison.OrdinalIgnoreCase))
                apps[i] = apps[i] with { RegisteredIds = [package[17..]] };
        }
        apps[packaged] = apps[packaged] with { AppId = package[17..] };
    }

    private static string Describe(int system, int own, DateTimeOffset latest)
    {
        if (system == 0 && own == 0) return L.T("暂无可用的使用记录");
        var parts = new List<string>();
        if (system > 0) parts.Add(L.F("Windows 切换计数 {0}", system));
        if (own > 0) parts.Add(L.F("iStart 启动 {0} 次，上次 {1:yyyy-MM-dd HH:mm}", own, latest.LocalDateTime));
        return string.Join(" · ", parts);
    }
}
