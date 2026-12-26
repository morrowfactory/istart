using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IStart;

public partial class MainWindow
{
    private readonly WebsiteIconCache siteIcons = new();

    private async void UpdateWebsiteIcons(List<MenuEntry> entries)
    {
        var sites = entries.Where(e => e.Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || e.Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            .Select(e => WebsiteHistory.IconOrigin(e.Target)).OfType<string>().ToHashSet();
        try
        {
            await siteIcons.UpdateAsync(EntryList.Resources, sites, readWebsiteSources && store.Library.ShowBrowserHistory,
                async (missing, token) =>
                {
                    await Task.Delay(120, token);
                    var icons = await Task.Run(() => WebsiteHistory.ReadIcons(missing, token), token);
                    return menuClosed || !store.Library.ShowBrowserHistory ? [] : icons;
                });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { RuntimeLog.Write("website-icons-failed " + ex.GetType().Name); }
    }
}

internal readonly record struct WebsiteIcon(BitmapSource? Image, bool Exact);

internal sealed class WebsiteIconCache
{
    private readonly Dictionary<string, WebsiteIcon> cache = new();
    private HashSet<string> displayed = [];
    private CancellationTokenSource? pending;

    internal void Clear(ResourceDictionary resources)
    {
        pending?.Cancel();
        cache.Clear();
        foreach (var key in displayed) resources.Remove(key);
        displayed = [];
    }

    internal void RetryMissing()
    {
        pending?.Cancel();
        foreach (var (key, icon) in cache)
            if (!icon.Exact) cache.Remove(key);
    }

    internal async Task UpdateAsync(ResourceDictionary resources, HashSet<string> sites, bool enabled,
        Func<string[], CancellationToken, Task<Dictionary<string, WebsiteIcon>>> read)
    {
        if (!enabled) Clear(resources);
        if (pending is { IsCancellationRequested: false } && displayed.SetEquals(sites)) return;
        pending?.Cancel();
        foreach (var key in displayed.Except(sites)) resources.Remove(key);
        displayed = sites;
        foreach (var key in sites)
            resources[key] = cache.GetValueOrDefault(key).Image ?? WebsiteHistory.Initial(new Uri(key));
        if (!enabled) return;
        var missing = sites.Except(cache.Keys).ToArray();
        if (missing.Length == 0) return;
        using var request = new CancellationTokenSource();
        pending = request;
        try
        {
            var results = await read(missing, request.Token);
            if (request.IsCancellationRequested) return;
            if (cache.Count + results.Count > 256) cache.Clear();
            foreach (var (key, icon) in results)
            {
                if (cache.Count < 256) cache[key] = icon;
                if (icon.Image is not null) resources[key] = icon.Image;
            }
        }
        finally { if (pending == request) pending = null; }
    }
}

internal static partial class WebsiteHistory
{
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern nint sqlite3_column_blob(nint statement, int column);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(nint statement, int column);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(nint statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int size, nint destroy);

    internal static string? IconOrigin(string value) => Address(value)?.GetLeftPart(UriPartial.Authority) is { } origin
        ? origin + "/" : null;

    internal static Dictionary<string, WebsiteIcon> ReadIcons(string[] origins, CancellationToken token, IEnumerable<string>? files = null)
    {
        var icons = new Dictionary<string, WebsiteIcon>();
        var targets = new List<(string Key, string Exact, string? Alternate)>();
        foreach (var key in origins.Distinct())
        {
            if (Address(key) is not { } uri) continue;
            var host = uri.HostNameType == UriHostNameType.Dns ? uri.IdnHost : uri.Host;
            var exact = uri.Scheme + "://" + host + (uri.IsDefaultPort ? "" : ":" + uri.Port) + "/";
            var alternate = uri.IsDefaultPort ? (uri.Scheme == "http" ? "https://" : "http://") + host + "/" : null;
            targets.Add((key, exact, alternate));
        }
        var complete = true;
        foreach (var path in files ?? Profiles().Select(p => Path.Combine(Path.GetDirectoryName(p)!, "Favicons")))
        {
            token.ThrowIfCancellationRequested();
            if (targets.All(t => icons.GetValueOrDefault(t.Key).Exact)) break;
            if (!File.Exists(path)) continue;
            try
            {
                WithSnapshot(path, token, db =>
                {
                    foreach (var (key, exact, alternate) in targets)
                    {
                        token.ThrowIfCancellationRequested();
                        // Keep looking for an exact match in later profiles, even after a fallback.
                        var current = icons.GetValueOrDefault(key);
                        if (current.Exact) continue;
                        if (ReadIcon(db, exact) is { } match) icons[key] = new(match, true);
                        else if (current.Image is null && alternate != null && ReadIcon(db, alternate) is { } fallback)
                            icons[key] = new(fallback, false);
                    }
                    return true;
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { complete = false; }
        }
        token.ThrowIfCancellationRequested();
        // A failed snapshot cannot establish that an icon is missing.
        if (complete)
            foreach (var target in targets) icons.TryAdd(target.Key, default);
        return icons;
    }

    private static BitmapSource? ReadIcon(nint db, string origin)
    {
        // Indexed prefix range includes all visited paths, excluding lookalike hosts and other ports.
        const string sql = """
            SELECT b.image_data FROM icon_mapping m JOIN favicon_bitmaps b ON b.icon_id=m.icon_id
            WHERE m.page_url>=?1 AND m.page_url<?2 AND length(b.image_data) BETWEEN 24 AND 262144
            GROUP BY b.id ORDER BY b.last_updated DESC, abs(b.width-32), b.width DESC LIMIT 5
            """;
        if (sqlite3_prepare_v2(db, sql, -1, out var statement, 0) != 0) throw new IOException("网站图标结构不支持");
        try
        {
            if (sqlite3_bind_text(statement, 1, origin, -1, -1) != 0 ||
                sqlite3_bind_text(statement, 2, origin[..^1] + "0", -1, -1) != 0) throw new IOException("网站图标查询失败");
            int code;
            while ((code = sqlite3_step(statement)) == 100)
            {
                var data = sqlite3_column_blob(statement, 0);
                var size = sqlite3_column_bytes(statement, 0);
                if (data == 0 || size is < 24 or > 262144) continue;
                var bytes = new byte[size];
                Marshal.Copy(data, bytes, 0, size);
                try
                {
                    using var stream = new MemoryStream(bytes);
                    var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    var frame = decoder.Frames[0];
                    if (frame.PixelWidth > 512 || frame.PixelHeight > 512) continue;
                    var bitmap = new CachedBitmap(frame, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    bitmap.Freeze();
                    return bitmap;
                }
                catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or FormatException or COMException) { }
            }
            if (code != 101) throw new IOException("网站图标快照读取不完整");
            return null;
        }
        finally { sqlite3_finalize(statement); }
    }

    internal static ImageSource Initial(Uri uri)
    {
        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
        var letter = new FormattedText(host.Length == 0 ? "?" : host[..1].ToUpperInvariant(), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 15, Brushes.White, 1);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawRoundedRectangle(Brushes.SteelBlue, null, new Rect(0, 0, 24, 24), 5, 5);
            dc.DrawText(letter, new Point((24 - letter.Width) / 2, (24 - letter.Height) / 2));
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
