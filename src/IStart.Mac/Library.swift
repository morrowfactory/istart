import Foundation

enum SectionID: Int, CaseIterable, Codable {
    case apps, files, folders, websites, mac

    var symbol: String {
        ["square.grid.2x2", "clock", "folder", "globe", "desktopcomputer"][rawValue]
    }

    func title(_ zh: Bool) -> String {
        let names = zh ? ["我的软件", "最近打开", "常用文件夹", "我的网站", "我的 Mac"]
                       : ["My Apps", "Recent Files", "Folders", "Websites", "My Mac"]
        return names[rawValue]
    }
}

enum Language: String, Codable {
    case system, zh, en
    var chinese: Bool {
        self == .zh || (self == .system && Locale.preferredLanguages.first?.hasPrefix("zh") == true)
    }
}

struct Entry: Identifiable, Codable {
    let section: SectionID
    let url: URL
    let title: String
    var detail = ""
    var count = 0
    var last = Date.distantPast
    var saved = false

    var id: String { url.isFileURL ? url.path : url.absoluteString }
    var subtitle: String { detail.isEmpty ? id : detail }

    static func local(_ url: URL) -> Entry? {
        guard url.isFileURL, (url.host ?? "").isEmpty || url.host == "localhost",
              let info = try? url.resourceValues(forKeys: [.isDirectoryKey, .localizedNameKey, .isPackageKey])
        else { return nil }
        let directory = info.isDirectory == true
        let app = directory && url.pathExtension.lowercased() == "app"
        let kind: SectionID = app ? .apps : (directory && info.isPackage != true ? .folders : .files)
        let name = info.localizedName ?? url.lastPathComponent
        return Entry(section: kind, url: url.standardizedFileURL,
                     title: app && name.hasSuffix(".app") ? String(name.dropLast(4)) : name,
                     detail: app ? (Bundle(url: url)?.bundleIdentifier ?? "") : "")
    }

    static func website(_ input: String, rootOnly: Bool = false) -> Entry? {
        let text = input.trimmingCharacters(in: .whitespacesAndNewlines)
        let value = text.contains("://") ? text : "https://" + text
        guard !text.isEmpty, !text.hasPrefix("/"), !text.contains("\\"),
              text.rangeOfCharacter(from: .whitespacesAndNewlines) == nil,
              var parts = URLComponents(string: value),
              let scheme = parts.scheme?.lowercased(), ["http", "https"].contains(scheme),
              let host = parts.host?.lowercased(), !host.isEmpty,
              parts.user == nil, parts.password == nil,
              parts.port.map({ (1...65535).contains($0) }) ?? true else { return nil }
        parts.scheme = scheme
        parts.host = host
        if rootOnly {
            parts.path = ""
            parts.query = nil
            parts.fragment = nil
        }
        if parts.path == "/" { parts.path = "" }
        guard let url = parts.url else { return nil }
        return Entry(section: .websites, url: url, title: host)
    }

    var safeToOpen: Bool {
        if section == .websites { return Entry.website(url.absoluteString)?.url == url }
        return url.isFileURL && ((url.host ?? "").isEmpty || url.host == "localhost")
    }
}

struct Library: Codable {
    var language: Language = .system
    var sidebar = true
    var list = false
    var allApps = false
    var recentFolders = false
    var recentWebsites = false
    var shortcut = true
    var trackApps = true
    var spotlight = false
    var browser = false
    var hidden = Set<String>()
    var items: [String: Entry] = [:]

    mutating func remember(_ entry: Entry, adding: Bool = false, now: Date = Date()) {
        guard entry.section != .mac, entry.safeToOpen else { return }
        if adding { hidden.remove(entry.id) }
        guard !hidden.contains(entry.id) else { return }
        var updated = entry
        let previous = items[entry.id]
        updated.saved = adding || previous?.saved == true
        updated.count = (previous?.count ?? 0) + (adding ? 0 : 1)
        updated.last = now
        items[entry.id] = updated
        if items.count > 500, let oldest = items.values.filter({ !$0.saved }).min(by: { $0.last < $1.last }) {
            items.removeValue(forKey: oldest.id)
        }
    }

    mutating func clearHistory() {
        items = items.filter { $0.value.saved }
        for key in items.keys {
            items[key]?.count = 0
            items[key]?.last = .distantPast
        }
    }

    func results(for section: SectionID, query: String, sources: [Entry], missing: Set<String> = []) -> [Entry] {
        let term = query.trimmingCharacters(in: .whitespacesAndNewlines)
        let searchAll = section == .apps && (allApps || !term.isEmpty)
        var matches: [String: Entry] = [:]
        for entry in sources + Array(items.values) where entry.section == section {
            guard entry.safeToOpen, section == .mac || (!hidden.contains(entry.id) && !missing.contains(entry.id)) else { continue }
            var row = entry
            if let previous = matches[row.id] {
                row.count += previous.count
                row.last = max(previous.last, row.last)
                row.saved = row.saved || previous.saved
            }
            matches[row.id] = row
        }

        let recent = section == .files || (section == .folders && recentFolders)
            || (section == .websites && recentWebsites)
        let ordered = matches.values.filter { row in
            if section == .apps && !searchAll && !row.saved && row.last == .distantPast { return false }
            return term.isEmpty || [row.title, row.id, row.detail].contains { $0.localizedStandardContains(term) }
        }.sorted { a, b in
            if section != .mac && !(section == .apps && allApps && term.isEmpty) {
                if !recent && a.count != b.count { return a.count > b.count }
                if a.last != b.last { return a.last > b.last }
            }
            let order = a.title.localizedStandardCompare(b.title)
            return order == .orderedSame ? a.id < b.id : order == .orderedAscending
        }
        if section == .files { return Array(ordered.prefix(100)) }
        if section == .websites || (section == .apps && (!allApps || !term.isEmpty)) {
            return Array(ordered.prefix(30))
        }
        return ordered
    }
}

struct LibraryStore {
    let file: URL
    private var backup: URL { file.appendingPathExtension("bak") }

    func read() throws -> Library {
        let manager = FileManager.default
        if !manager.fileExists(atPath: file.path) && !manager.fileExists(atPath: backup.path) {
            return Library()
        }
        do { return try JSONDecoder().decode(Library.self, from: Data(contentsOf: file)) }
        catch { return try JSONDecoder().decode(Library.self, from: Data(contentsOf: backup)) }
    }

    func write(_ library: Library, purgeBackup: Bool = false) throws {
        let manager = FileManager.default
        try manager.createDirectory(at: file.deletingLastPathComponent(), withIntermediateDirectories: true,
                                    attributes: [.posixPermissions: 0o700])
        let data = try JSONEncoder().encode(library)
        if purgeBackup {
            if manager.fileExists(atPath: backup.path) { try manager.removeItem(at: backup) }
        } else if let old = try? Data(contentsOf: file), (try? JSONDecoder().decode(Library.self, from: old)) != nil {
            try old.write(to: backup, options: .atomic)
        }
        try data.write(to: file, options: .atomic)
    }
}
