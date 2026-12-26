using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IStart;

internal static partial class SmokeTest
{
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint db, int flags, nint vfs);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_close(nint db);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int sqlite3_exec(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, nint callback, nint context, nint error);
    private static void VerifyWebsiteHistory(string fixture)
    {
        var now = DateTimeOffset.UtcNow;
        var first = Path.Combine(fixture, "Chrome History");
        var second = Path.Combine(fixture, "Edge History");
        void Create(string path, string rows)
        {
            Check(sqlite3_open_v2(path, out var db, 6, 0) == 0, "创建隔离网站历史夹具");
            try { Check(sqlite3_exec(db, "CREATE TABLE urls(id INTEGER PRIMARY KEY,url LONGVARCHAR,title LONGVARCHAR,visit_count INTEGER NOT NULL,typed_count INTEGER NOT NULL DEFAULT 0,last_visit_time INTEGER NOT NULL,hidden INTEGER NOT NULL DEFAULT 0); INSERT INTO urls(url,title,visit_count,last_visit_time,hidden) VALUES " + rows, 0, 0, 0) == 0, "写入隔离网站历史夹具"); }
            finally { sqlite3_close(db); }
        }
        var older = now.AddHours(-2).ToFileTime() / 10;
        var newer = now.ToFileTime() / 10;
        Create(first, $"('https://work.example/a','工作网站',8,{older},0),('http://work.example:80/b','工作网站',2,{older - 1},0),('https://hidden.example/','隐藏',99,{newer},1)");
        Create(second, $"('https://work.example:443/c','工作网站',5,{newer - 1},0),('https://recent.example/news','最近网站',1,{newer},0),('file:///private.txt','本机文件',99,{newer},0)");
        var history = WebsiteHistory.Read(CancellationToken.None, [first, second]);
        Check(history.ReadProfiles == 2 && history.FailedProfiles == 0 && history.Visits.Count == 4, "双浏览器读取且过滤隐藏记录及本机文件");
        var frequent = WebsiteHistory.Build(history.Visits, [], false, "", new HashSet<string>());
        Check(frequent.Count == 2 && frequent[0].Target == "https://work.example/", "网站按域名合并并以访问次数排序");
        Check(WebsiteHistory.Build(history.Visits, [], true, "", new HashSet<string>())[0].Target == "https://recent.example/", "最近网站按时间排序");
        Check(WebsiteHistory.Build(history.Visits, [], false, "recent", new HashSet<string>()).Single().Target == "https://recent.example/", "网站地址搜索");
        Check(WebsiteHistory.Build(history.Visits, [], false, "", new HashSet<string> { "https://work.example/" }).Count == 1, "网站临时隐藏");
        var bad = Path.Combine(fixture, "unsupported-history");
        File.WriteAllText(bad, "not sqlite");
        Check(WebsiteHistory.Read(CancellationToken.None, [bad]).FailedProfiles == 1, "损坏历史明确报告失败");
        VerifyWebsiteIcons(fixture, bad);
    }

    private static void VerifyWebsiteIcons(string fixture, string broken)
    {
        const string https = "https://work.example/", http = "http://work.example/", missing = "https://missing.example/";
        const string png = "89504E470D0A1A0A0000000D4948445200000001000000010804000000B51C0C020000000B4944415478DA6364F80F00010501012718E3660000000049454E44AE426082";
        const string wide = "89504E470D0A1A0A0000000D49484452000000020000000108020000007B40E8DD0000000F49444154789C63F8CFC0C0F09F010007FF01FF017F89A70000000049454E44AE426082";
        string Create(string name, string mappings, string data)
        {
            var path = Path.Combine(fixture, name);
            Check(sqlite3_open_v2(path, out var db, 6, 0) == 0, "创建网站图标测试库");
            try
            {
                var sql = $"""
                    CREATE TABLE icon_mapping(page_url TEXT,icon_id INTEGER);
                    CREATE TABLE favicon_bitmaps(id INTEGER PRIMARY KEY,icon_id INTEGER,last_updated INTEGER,width INTEGER,image_data BLOB);
                    INSERT INTO icon_mapping VALUES {mappings};
                    INSERT INTO favicon_bitmaps VALUES (1,1,10,32,X'{data}'),(2,2,20,32,zeroblob(64));
                    """;
                Check(sqlite3_exec(db, sql, 0, 0, 0) == 0, "写入网站图标");
            }
            finally { sqlite3_close(db); }
            return path;
        }
        var chrome = Create("Chrome Default Favicons", "('http://work.example/path',1),('https://bad.example/',2)", png);
        var profile = Create("Chrome Profile 1 Favicons", "('http://work.example:8080/path',1),('https://www.work.example/',1),('https://work.example.evil/',1)", png);
        var edge = Create("Edge Default Favicons", "('https://work.example/path',1),('https://work.example:8443/',1),('https://missing.example/new',1)", wide);
        Dictionary<string, WebsiteIcon> Read(string[] origins, params string[] paths)
            => WebsiteHistory.ReadIcons(origins, CancellationToken.None, paths);

        Check(WebsiteHistory.IconOrigin("https://work.example:443/private?token=test#part") == https
            && WebsiteHistory.IconOrigin("http://work.example:80/path") == http
            && WebsiteHistory.IconOrigin("https://user:pass@work.example/") == null
            && WebsiteHistory.IconOrigin("file:///private") == null, "图标仅使用无凭据的 HTTP(S) 来源");
        Check(Read([https], chrome)[https] is { Exact: false, Image.PixelWidth: 1 }
            && Read([http], edge)[http] is { Exact: false, Image.PixelWidth: 2 }, "默认端口双向跨协议补图");
        foreach (var paths in new[] { new[] { chrome, profile, edge }, new[] { edge, profile, chrome } })
        {
            var icons = Read([https, http, "https://bad.example/"], paths);
            Check(icons[https] is { Exact: true, Image: { PixelWidth: 2, IsFrozen: true } }
                && icons[http] is { Exact: true, Image.PixelWidth: 1 } && icons["https://bad.example/"].Image == null,
                "多浏览器配置精确匹配优先并跳过损坏图片");
        }
        const string port = "http://work.example:8080/";
        var ports = Read([https, port], profile);
        Check(ports[https].Image == null && ports[port].Exact,
            "子域名、相似域名和非默认端口不串图");
        var isolated = Read(["https://work.example:8080/", "http://work.example:8443/", "http://work.example:443/",
            "https://work.example:80/", "https://work.example:8888/"], chrome, profile, edge);
        Check(isolated.Count == 5 && isolated.Values.All(i => i.Image == null), "非默认端口隔离协议及端口");
        Check(!Read([missing], broken).ContainsKey(missing) && Read([https], broken, edge)[https].Exact,
            "损坏库不记为缺图且继续读取其他配置");

        var panel = new System.Windows.Controls.StackPanel();
        var image = new System.Windows.Controls.Image();
        panel.Children.Add(image);
        ShellIcon.SetTarget(image, https);
        var cache = new WebsiteIconCache();
        var reads = 0;
        string[] files = [chrome];
        Task<Dictionary<string, WebsiteIcon>> Load(string[] keys, CancellationToken token)
        {
            reads++;
            return Task.FromResult(WebsiteHistory.ReadIcons(keys, token, files));
        }
        void Show(bool enabled = true) => cache.UpdateAsync(panel.Resources, [https, http, missing], enabled, Load).GetAwaiter().GetResult();
        Show(false);
        Check(image.Source is DrawingImage && reads == 0, "关闭历史只显示首字母");
        for (var i = 0; i < 10; i++) Show();
        Check(reads == 1 && image.Source is BitmapSource { PixelWidth: 1 }
            && panel.Resources[missing] is DrawingImage, "连续刷新十次只读取一次，缺图保留首字母");
        var exact = panel.Resources[http];
        files = [chrome, edge];
        cache.RetryMissing();
        Show();
        Check(reads == 2 && image.Source is BitmapSource { PixelWidth: 2 }
            && panel.Resources[missing] is BitmapSource && panel.Resources[http] == exact, "刷新后重试缺图和跨协议图标，保留精确命中");
        Show(false);
        Check(reads == 2 && image.Source is DrawingImage, "关闭历史移除真实图标");
        Show();
        Check(reads == 3, "重新启用后重新读取");
        cache.Clear(panel.Resources);
        Check(!panel.Resources.Contains(https) && !panel.Resources.Contains(missing), "清理图标和首字母资源");
        cache.UpdateAsync(panel.Resources, [https], true, (keys, token) =>
        {
            var late = Read(keys, edge);
            cache.Clear(panel.Resources);
            Check(token.IsCancellationRequested, "清理时取消后台请求");
            return Task.FromResult(late);
        }).GetAwaiter().GetResult();
        Check(!panel.Resources.Contains(https), "清理后拒绝过期结果回写");
        files = [broken];
        Show();
        files = [edge];
        Show();
        Check(reads == 5 && image.Source is BitmapSource { PixelWidth: 2 }, "读取失败后可立即重试");
    }
}
