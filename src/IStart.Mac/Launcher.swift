import AppKit
import ServiceManagement

final class Launcher: ObservableObject {
    let store: LibraryStore
    let testing: Bool
    private var writable = true
    private var purgeBackup = false
    private let recent = RecentDocuments()
    private let worker = DispatchQueue(label: "iStart.discovery", qos: .userInitiated)
    private var browserGeneration = 0
    private var browserCache: [String: [Entry]] = [:]
    private var appIndex: [Entry] = []
    private var running: [Entry] = []
    private var folders: [Entry] = []
    private var computer: [Entry] = []
    private var documents: [Entry] = []
    private var missing = Set<String>()

    @Published var library: Library {
        didSet {
            guard writable else { return }
            do {
                try store.write(library, purgeBackup: purgeBackup)
                storageError = false
            } catch { storageError = true }
            purgeBackup = false
            if oldValue.language != library.language {
                message = ""
                computer = LocalSources.computer(chinese: zh)
            }
            if oldValue.shortcut != library.shortcut { configureHotKey() }
            if oldValue.spotlight != library.spotlight { refreshDocuments() }
            if oldValue.browser != library.browser { refreshBrowser() }
            if oldValue.trackApps != library.trackApps { readRunning() }
            updateResults()
        }
    }
    @Published private(set) var rows = [Entry]()
    @Published var section = SectionID.apps {
        didSet { message = ""; query = ""; settings = false; focusSearch() }
    }
    @Published var query = "" { didSet { updateResults() } }
    @Published var selected = 0
    @Published var settings = false
    @Published var focusID = 0
    @Published var shortcutName = ""
    @Published var message = ""
    @Published var refreshed: Date?
    @Published var refreshing = false
    @Published var storageError = false
    @Published var failedHistory = false
    @Published var failedSpotlight = false
    @Published var loginEnabled = false
    var dismiss: () -> Void = {}
    var configureHotKey: () -> Void = {}
    var presentingDialog = false
    var zh: Bool { library.language.chinese }
    var columns: Int { library.list || section == .files || section == .mac ? 1 : (library.sidebar ? 5 : 6) }
    var warning: String {
        if storageError { return t("资料库读写失败，已保留原文件", "Library error. Original data preserved.") }
        if !message.isEmpty { return message }
        if failedSpotlight { return t("无法更新聚焦记录", "Spotlight unavailable") }
        if failedHistory { return t("部分浏览器历史无法读取", "Browser history unavailable") }
        if library.shortcut && shortcutName.isEmpty && !testing { return t("快捷键已占用，请用菜单栏", "Shortcut busy. Use the menu bar.") }
        return ""
    }

    init(store: LibraryStore, testing: Bool) {
        self.store = store
        self.testing = testing
        do { library = try store.read() }
        catch {
            library = Library()
            writable = false
            storageError = true
        }
        if !testing { loginEnabled = SMAppService.mainApp.status == .enabled }
    }

    func t(_ zhText: String, _ enText: String) -> String { zh ? zhText : enText }

    func focusSearch() { focusID += 1 }

    func updateResults() {
        let sources: [Entry]
        switch section {
        case .apps: sources = appIndex + running
        case .files: sources = documents
        case .folders: sources = folders + documents
        case .websites: sources = LocalSources.groupSites(browserCache.values.flatMap { $0 })
        case .mac: sources = computer
        }
        rows = library.results(for: section, query: query, sources: sources, missing: missing)
        selected = 0
    }

    func refresh() {
        guard !refreshing else { return }
        refreshing = true
        message = ""
        readRunning()
        refreshDocuments()
        refreshBrowser()
        let chinese = zh
        let local = library.items.values.filter { $0.url.isFileURL }
        worker.async {
            let missing = Set(local.filter { !FileManager.default.fileExists(atPath: $0.url.path) }.map(\.id))
            let apps = LocalSources.applications()
            let folders = LocalSources.folders()
            let mac = LocalSources.computer(chinese: chinese)
            DispatchQueue.main.async {
                self.refreshing = false
                self.missing = missing
                if !apps.isEmpty { self.appIndex = apps }
                else { self.message = self.t("未能更新软件列表", "Could not refresh apps") }
                self.folders = folders
                if chinese == self.zh { self.computer = mac }
                self.refreshed = Date()
                self.updateResults()
            }
        }
    }

    private func readRunning() {
        running = []
        guard !testing, library.trackApps else { return }
        for app in NSWorkspace.shared.runningApplications where app.activationPolicy == .regular {
            if let url = app.bundleURL, url != Bundle.main.bundleURL, var entry = Entry.local(url) {
                entry.last = app.launchDate ?? .distantPast
                running.append(entry)
            }
        }
    }

    @objc func activated(_ notification: Notification) {
        guard library.trackApps, !testing,
              let app = notification.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
              app.activationPolicy == .regular, let url = app.bundleURL, url != Bundle.main.bundleURL,
              let entry = Entry.local(url), entry.section == .apps else { return }
        // A launch from iStart can immediately activate that same application.
        if let last = library.items[entry.id]?.last, Date().timeIntervalSince(last) < 2 { return }
        library.remember(entry)
    }

    private func refreshDocuments() {
        recent.cancel()
        failedSpotlight = false
        guard library.spotlight, !testing else { documents = []; return }
        recent.refresh { [weak self] entries in
            guard let self else { return }
            if let entries { self.documents = entries }
            self.failedSpotlight = entries == nil
            self.updateResults()
        }
    }

    private func refreshBrowser() {
        browserGeneration += 1
        failedHistory = false
        guard library.browser, !testing else { browserCache = [:]; return }
        let generation = browserGeneration
        let cache = browserCache
        worker.async {
            let base = LocalSources.home.appendingPathComponent("Library/Application Support")
            var updated = cache
            var failed = false
            var found = false
            for name in ["Google/Chrome", "Microsoft Edge"] {
                let url = base.appendingPathComponent("\(name)/Default/History")
                guard FileManager.default.fileExists(atPath: url.path) else {
                    if cache[name] != nil { failed = true }
                    continue
                }
                found = true
                do { updated[name] = try LocalSources.browserHistory(url) }
                catch { failed = true }
            }
            let result = updated
            let incomplete = failed || !found
            DispatchQueue.main.async {
                guard self.browserGeneration == generation else { return }
                self.browserCache = result
                self.failedHistory = incomplete
                self.updateResults()
            }
        }
    }

    func move(_ offset: Int) {
        selected = min(max(0, rows.count - 1), max(0, selected + offset))
    }

    func openSelected() {
        if rows.indices.contains(selected) { open(rows[selected]) }
    }

    func open(_ entry: Entry) {
        guard !testing, entry.safeToOpen, NSWorkspace.shared.open(entry.url) else {
            message = t("无法打开，请检查位置或访问权限", "Unable to open. Check the path or permissions.")
            return
        }
        if entry.section != .mac { library.remember(entry) }
        if entry.section == .files, let folder = Entry.local(entry.url.deletingLastPathComponent()) {
            library.remember(folder)
        }
        dismiss()
    }

    func screenshot() {
        let url = URL(fileURLWithPath: "/System/Applications/Utilities/Screenshot.app")
        guard !testing, FileManager.default.fileExists(atPath: url.path) else {
            message = t("请按 ⇧⌘5 使用系统截屏", "Use ⇧⌘5 for Screenshot")
            return
        }
        dismiss()
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) {
            NSWorkspace.shared.openApplication(at: url, configuration: .init()) { _, error in
                if error != nil { DispatchQueue.main.async { self.message = self.t("请按 ⇧⌘5 截屏", "Use ⇧⌘5 for Screenshot") } }
            }
        }
    }

    @discardableResult
    func add(_ urls: [URL]) -> Bool {
        let additions = urls.prefix(100).compactMap { url -> Entry? in
            if url.isFileURL {
                guard url.standardizedFileURL != Bundle.main.bundleURL.standardizedFileURL else { return nil }
                return Entry.local(url)
            }
            return Entry.website(url.absoluteString)
        }
        guard let first = additions.first else {
            message = t("请添加本地项目或 HTTP(S) 网址", "Add a local item or HTTP(S) address")
            return false
        }
        var next = library
        for entry in additions {
            missing.remove(entry.id)
            next.remember(entry, adding: true)
        }
        library = next
        section = first.section
        message = t("已添加 \(additions.count) 项", "Added \(additions.count)")
        return true
    }

    func chooseItems() {
        presentingDialog = true
        defer { presentingDialog = false; focusSearch() }
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = true
        panel.prompt = t("添加", "Add")
        if section == .apps { panel.directoryURL = LocalSources.applicationRoots[0] }
        if panel.runModal() == .OK { add(panel.urls) }
    }

    func enterWebsite() {
        presentingDialog = true
        defer { presentingDialog = false; focusSearch() }
        let alert = NSAlert()
        alert.messageText = t("添加网站", "Add Website")
        let input = NSTextField(frame: NSRect(x: 0, y: 0, width: 330, height: 24))
        input.placeholderString = "https://example.com"
        alert.accessoryView = input
        alert.window.initialFirstResponder = input
        alert.addButton(withTitle: t("添加", "Add"))
        alert.addButton(withTitle: t("取消", "Cancel"))
        if alert.runModal() == .alertFirstButtonReturn {
            if let website = Entry.website(input.stringValue) { add([website.url]) }
            else { message = t("请输入有效的 HTTP(S) 网址", "Enter a valid HTTP(S) address") }
        }
    }

    func clearHistory() {
        presentingDialog = true
        defer { presentingDialog = false }
        let alert = NSAlert()
        alert.messageText = t("清除 iStart 使用记录？", "Clear iStart activity?")
        alert.informativeText = t("保留手动添加的入口。系统和浏览器记录不受影响。",
                                  "Saved shortcuts stay. System and browser history are unchanged.")
        alert.addButton(withTitle: t("清除", "Clear"))
        alert.addButton(withTitle: t("取消", "Cancel"))
        if alert.runModal() == .alertFirstButtonReturn {
            purgeBackup = true
            library.clearHistory()
        }
    }

    func setLogin(_ enabled: Bool) {
        guard !testing else { return }
        do {
            if enabled { try SMAppService.mainApp.register() }
            else { try SMAppService.mainApp.unregister() }
            message = SMAppService.mainApp.status == .requiresApproval
                ? t("请在系统设置的登录项中允许 iStart", "Allow iStart in System Settings → Login Items") : ""
        } catch { message = t("请将 iStart 放入应用程序后检查登录项", "Install in Applications and check Login Items") }
        loginEnabled = SMAppService.mainApp.status == .enabled
    }
}
