import AppKit
import SQLite3

enum LocalSources {
    static let home = FileManager.default.homeDirectoryForCurrentUser
    static let applicationRoots = [
        URL(fileURLWithPath: "/Applications"), URL(fileURLWithPath: "/System/Applications"),
        home.appendingPathComponent("Applications")
    ]

    static func applications(in roots: [URL] = applicationRoots) -> [Entry] {
        var entries: [Entry] = []
        func scan(_ folder: URL, nested: Bool) {
            let keys: Set<URLResourceKey> = [.isDirectoryKey, .isPackageKey, .isSymbolicLinkKey]
            guard let urls = try? FileManager.default.contentsOfDirectory(at: folder,
                includingPropertiesForKeys: Array(keys), options: [.skipsHiddenFiles]) else { return }
            for url in urls {
                if url.pathExtension.lowercased() == "app" {
                    if let entry = Entry.local(url), entry.section == .apps, entry.detail != Bundle.main.bundleIdentifier {
                        entries.append(entry)
                    }
                } else if !nested, let info = try? url.resourceValues(forKeys: keys),
                          info.isDirectory == true, info.isPackage != true, info.isSymbolicLink != true {
                    scan(url, nested: true)
                }
            }
        }
        for folder in roots { scan(folder, nested: false) }
        return entries
    }

    static func folders() -> [Entry] {
        (["", "Desktop", "Documents", "Downloads", "Pictures", "Movies", "Music", "Applications"]
            .map { home.appendingPathComponent($0) } + [applicationRoots[0]]).compactMap(Entry.local)
    }

    static func computer(chinese: Bool) -> [Entry] {
        let shortcuts = [
            ("/System/Applications/System Settings.app", "系统设置", "System Settings"),
            ("/Applications", "应用程序", "Applications"),
            ("/System/Applications/Utilities", "实用工具", "Utilities"),
            ("/System/Applications/Utilities/Activity Monitor.app", "活动监视器", "Activity Monitor"),
            ("/System/Applications/Utilities/Disk Utility.app", "磁盘工具", "Disk Utility"),
            ("/System/Applications/App Store.app", "App Store", "App Store"),
            (home.path, "个人文件夹", "Home"),
            (home.appendingPathComponent(".Trash").path, "废纸篓", "Trash")
        ]
        var entries = shortcuts.map { path, zh, en in
            Entry(section: .mac, url: URL(fileURLWithPath: path), title: chinese ? zh : en)
        }
        let keys: Set<URLResourceKey> = [.volumeNameKey, .volumeTotalCapacityKey,
                                         .volumeAvailableCapacityKey, .volumeIsLocalKey]
        let volumes = FileManager.default.mountedVolumeURLs(includingResourceValuesForKeys: Array(keys),
                                                           options: [.skipHiddenVolumes]) ?? []
        for url in volumes {
            guard let info = try? url.resourceValues(forKeys: keys), info.volumeIsLocal == true,
                  let total = info.volumeTotalCapacity, let free = info.volumeAvailableCapacity else { continue }
            let format = { (size: Int) in ByteCountFormatter.string(fromByteCount: Int64(size), countStyle: .file) }
            let summary = chinese ? "可用 \(format(free)) / 共 \(format(total))" : "\(format(free)) free of \(format(total))"
            entries.append(Entry(section: .mac, url: url, title: info.volumeName ?? url.path, detail: summary))
        }
        return entries
    }

    static func browserHistory(_ path: URL) throws -> [Entry] {
        var db: OpaquePointer?
        defer { sqlite3_close(db) }
        guard sqlite3_open_v2(path.path, &db, SQLITE_OPEN_READONLY, nil) == SQLITE_OK else {
            throw CocoaError(.fileReadNoPermission)
        }
        sqlite3_busy_timeout(db, 250)
        var statement: OpaquePointer?
        defer { sqlite3_finalize(statement) }
        let sql = """
            SELECT url, visit_count, last_visit_time FROM urls
            WHERE hidden = 0 AND last_visit_time > 0
            ORDER BY last_visit_time DESC LIMIT 1000
            """
        guard sqlite3_prepare_v2(db, sql, -1, &statement, nil) == SQLITE_OK else {
            throw CocoaError(.fileReadCorruptFile)
        }
        var entries: [Entry] = []
        while true {
            let step = sqlite3_step(statement)
            if step == SQLITE_DONE { break }
            guard step == SQLITE_ROW else { throw CocoaError(.fileReadUnknown) }
            guard let raw = sqlite3_column_text(statement, 0) else { continue }
            let text = String(cString: raw)
            guard text.hasPrefix("https://") || text.hasPrefix("http://"),
                  var site = Entry.website(text, rootOnly: true) else { continue }
            site.last = Date(timeIntervalSince1970: sqlite3_column_double(statement, 2) / 1_000_000 - 11_644_473_600)
            site.count = max(1, Int(sqlite3_column_int(statement, 1)))
            entries.append(site)
        }
        return groupSites(entries)
    }

    static func groupSites(_ entries: [Entry]) -> [Entry] {
        var domains: [String: Entry] = [:]
        for site in entries {
            guard let previous = domains[site.title] else { domains[site.title] = site; continue }
            var latest = previous.last > site.last ? previous : site
            latest.count = previous.count + site.count
            domains[site.title] = latest
        }
        return Array(domains.values)
    }
}

// One bounded snapshot of Spotlight metadata. Never enumerate the disk or read document contents.
final class RecentDocuments: NSObject {
    private var query: NSMetadataQuery?
    private var completion: (([Entry]?) -> Void)?
    private var timeout: Timer?

    func cancel() {
        timeout?.invalidate()
        NotificationCenter.default.removeObserver(self)
        query?.stop()
        query = nil
        completion = nil
    }

    func refresh(_ finished: @escaping ([Entry]?) -> Void) {
        cancel()
        let search = NSMetadataQuery()
        query = search
        completion = finished
        search.searchScopes = ["Desktop", "Downloads", "Documents"].map {
            LocalSources.home.appendingPathComponent($0)
        }
        let since = Date(timeIntervalSinceNow: -30 * 86400)
        search.predicate = NSPredicate(format: "kMDItemLastUsedDate >= %@ AND kMDItemContentTypeTree == 'public.data'",
                                      since as NSDate)
        search.sortDescriptors = [NSSortDescriptor(key: "kMDItemLastUsedDate", ascending: false)]
        NotificationCenter.default.addObserver(self, selector: #selector(gathered),
            name: .NSMetadataQueryDidFinishGathering, object: search)
        timeout = Timer.scheduledTimer(withTimeInterval: 8, repeats: false) { [weak self] _ in self?.finish(nil) }
        if !search.start() { finish(nil) }
    }

    @objc private func gathered() {
        guard let query else { return }
        query.disableUpdates()
        var entries = [Entry]()
        for i in 0..<min(query.resultCount, 100) {
            guard let item = query.result(at: i) as? NSMetadataItem,
                  let path = item.value(forAttribute: "kMDItemPath") as? String,
                  let last = item.value(forAttribute: "kMDItemLastUsedDate") as? Date,
                  var file = Entry.local(URL(fileURLWithPath: path)), file.section == .files else { continue }
            file.last = last
            entries.append(file)
            if var folder = Entry.local(file.url.deletingLastPathComponent()), folder.section == .folders {
                folder.count = 1
                folder.last = last
                entries.append(folder)
            }
        }
        finish(entries)
    }

    private func finish(_ entries: [Entry]?) {
        let callback = completion
        cancel()
        callback?(entries)
    }
}
