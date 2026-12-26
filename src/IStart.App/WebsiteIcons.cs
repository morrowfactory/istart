using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IStart;

public partial class MainWindow
{
    private readonly Dictionary<string, ImageSource> siteIcons = new();
    private HashSet<string> displayedSites = [];
    private CancellationTokenSource? pendingIcons;

    private async void UpdateWebsiteIcons(List<MenuEntry> entries)
    {
        var sites = entries.Where(e => e.Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || e.Target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            .Select(e => Uri.TryCreate(e.Target, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) + "/" : null)
            .OfType<string>().ToHashSet();
        var enabled = readWebsiteSources && store.Library.ShowBrowserHistory;
        if (!enabled) siteIcons.Clear();
        foreach (var key in displayedSites.Except(sites)) EntryList.Resources.Remove(key);
        displayedSites = sites;
        pendingIcons?.Cancel();
        foreach (var key in sites)
            EntryList.Resources[key] = siteIcons.GetValueOrDefault(key) ?? WebsiteHistory.Initial(new Uri(key));
        if (!enabled || sites.Count == 0) return;
        var missing = sites.Except(siteIcons.Keys).ToArray();
        if (missing.Length == 0) return;
        using var request = new CancellationTokenSource();
        pendingIcons = request;
        try
        {
            await Task.Delay(120, request.Token);
            var icons = await Task.Run(() => WebsiteHistory.ReadIcons(missing, request.Token), request.Token);
            if (request.IsCancellationRequested || !store.Library.ShowBrowserHistory || menuClosed) return;
            if (siteIcons.Count + icons.Count > 256) siteIcons.Clear();
            foreach (var (key, icon) in icons) EntryList.Resources[key] = siteIcons[key] = icon;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { RuntimeLog.Write("website-icons-failed " + ex.GetType().Name); }
        finally { if (pendingIcons == request) pendingIcons = null; }
    }
}

internal static partial class WebsiteHistory
{
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern nint sqlite3_column_blob(nint statement, int column);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_column_bytes(nint statement, int column);
    [DllImport(Sqlite, CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_bind_text(nint statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int size, nint destroy);

    internal static Dictionary<string, ImageSource> ReadIcons(string[] origins, CancellationToken token, IEnumerable<string>? files = null)
    {
        var icons = new Dictionary<string, ImageSource>();
        foreach (var path in files ?? Profiles().Select(p => Path.Combine(Path.GetDirectoryName(p)!, "Favicons")))
        {
            token.ThrowIfCancellationRequested();
            if (icons.Count == origins.Length) break;
            if (!File.Exists(path)) continue;
            try
            {
                WithSnapshot(path, token, db =>
                {
                    foreach (var origin in origins)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!icons.ContainsKey(origin) && ReadIcon(db, origin) is { } icon) icons[origin] = icon;
                    }
                    return true;
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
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
        if (sqlite3_prepare_v2(db, sql, -1, out var statement, 0) != 0) return null;
        try
        {
            if (sqlite3_bind_text(statement, 1, origin, -1, -1) != 0 ||
                sqlite3_bind_text(statement, 2, origin[..^1] + "0", -1, -1) != 0) return null;
            while (sqlite3_step(statement) == 100)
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
                catch (Exception ex) when (ex is IOException or NotSupportedException or ArgumentException or COMException) { }
            }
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
