import Foundation
import SQLite3

@main
enum Checks {
    static func main() throws {
        let fm = FileManager.default
        let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try fm.createDirectory(at: root, withIntermediateDirectories: true)
        defer { try? fm.removeItem(at: root) }
        let store = LibraryStore(file: root.appendingPathComponent("library.json"))
        var lib = try store.read()
        let app = root.appendingPathComponent("Utilities/Unique.app")
        try fm.createDirectory(at: app, withIntermediateDirectories: true)
        let found = LocalSources.applications(in: [root])
        precondition(found.count == 1 && found[0].section == .apps)
        let all = (0..<45).map { Entry(section: .apps, url: root.appendingPathComponent("app\($0)"),
                                      title: "App \($0)", count: 50 - $0, last: Date()) } + found
        precondition(lib.results(for: .apps, query: "", sources: all).count == 30)
        precondition(lib.results(for: .apps, query: "unique", sources: all).first?.id == found[0].id)
        lib.allApps = true
        precondition(lib.results(for: .apps, query: "", sources: all).count == 46)

        let file = root.appendingPathComponent("文档.txt")
        try Data().write(to: file)
        let doc = Entry.local(file)!
        precondition(doc.section == .files && Entry.local(root)?.section == .folders)
        lib.remember(doc, adding: true)
        lib.hidden.insert(doc.id)
        precondition(lib.results(for: .files, query: "", sources: [doc]).isEmpty)
        lib.remember(doc, adding: true)
        lib.remember(doc)
        precondition(lib.results(for: .files, query: "文档", sources: [doc]).count == 1)
        precondition(lib.results(for: .files, query: "", sources: [], missing: [doc.id]).isEmpty)
        precondition(fm.fileExists(atPath: file.path))

        for invalid in ["file:///tmp/a", "javascript:alert(1)", "x://evil", "http://user:password@host",
                        "https://", "example .org", "https://invalid:65536"] {
            precondition(Entry.website(invalid) == nil, invalid)
        }
        let a = Entry.website("Example.com/path?q=1")!
        let b = Entry.website("https://other.example/")!
        precondition(a.id == "https://example.com/path?q=1")
        lib.remember(a, now: Date(timeIntervalSince1970: 10))
        lib.remember(a, now: Date(timeIntervalSince1970: 20))
        lib.remember(b, now: Date(timeIntervalSince1970: 30))
        precondition(lib.results(for: .websites, query: "", sources: []).first?.id == a.id)
        lib.recentWebsites = true
        precondition(lib.results(for: .websites, query: "", sources: []).first?.id == b.id)
        try store.write(lib)
        try store.write(lib)
        try Data("invalid".utf8).write(to: store.file)
        var recovered = try store.read()
        precondition(recovered.recentWebsites && recovered.items[doc.id]?.saved == true)
        recovered.clearHistory()
        try store.write(recovered, purgeBackup: true)
        let cleared = try store.read()
        precondition(cleared.items.count == 1 && cleared.items[doc.id]?.count == 0)
        precondition(!fm.fileExists(atPath: store.file.appendingPathExtension("bak").path))

        let history = root.appendingPathComponent("History")
        var db: OpaquePointer?
        precondition(sqlite3_open(history.path, &db) == SQLITE_OK)
        let sql = """
            CREATE TABLE urls(url TEXT, visit_count INTEGER, last_visit_time INTEGER, hidden INTEGER);
            INSERT INTO urls VALUES
            ('https://example.org/one?secret', 4, 13300000000000000, 0),
            ('https://example.org/two', 2, 13300000000000001, 0),
            ('https://hidden.example', 2, 13300000000000001, 1),
            ('file:///private', 1, 13300000000000001, 0);
            """
        precondition(sqlite3_exec(db, sql, nil, nil, nil) == SQLITE_OK)
        sqlite3_close(db)
        let before = try Data(contentsOf: history)
        let sites = try LocalSources.browserHistory(history)
        let after = try Data(contentsOf: history)
        precondition(before == after && sites.count == 1 && sites[0].count == 6 && sites[0].id == "https://example.org")
        var older = Entry.website("http://example.org")!
        older.count = 3
        let merged = LocalSources.groupSites([older] + sites)
        precondition(merged.count == 1 && merged[0].count == 9 && merged[0].id == "https://example.org")
        print("iStart core checks passed")
    }
}
