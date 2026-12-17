import AppKit
import Carbon.HIToolbox
import SwiftUI

final class MenuPanel: NSPanel {
    override var canBecomeKey: Bool { true }
}

final class AppDelegate: NSObject, NSApplicationDelegate {
    private var status: NSStatusItem!
    private var panel: MenuPanel!
    private var model: Launcher!
    private var hotKey: EventHotKeyRef?
    private var keyMonitor: Any?
    private let testing = CommandLine.arguments.contains("--ui-test")

    func applicationDidFinishLaunching(_ notification: Notification) {
        let manager = FileManager.default
        let root = testing ? manager.temporaryDirectory.appendingPathComponent(UUID().uuidString)
            : manager.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("iStart")
        model = Launcher(store: LibraryStore(file: root.appendingPathComponent("library.json")), testing: testing)
        model.dismiss = { [weak self] in self?.hide() }
        model.configureHotKey = { [weak self] in self?.registerHotKey() }

        let main = NSMenu()
        let editing = NSMenu()
        for (title, selector, key) in [("Cut", "cut:", "x"), ("Copy", "copy:", "c"),
                                       ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a"),
                                       ("Undo", "undo:", "z"), ("Redo", "redo:", "Z")] {
            editing.addItem(withTitle: title, action: Selector(selector), keyEquivalent: key)
        }
        let editItem = NSMenuItem()
        main.addItem(editItem)
        editItem.submenu = editing
        NSApp.mainMenu = main

        status = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = status.button {
            let icon = NSImage(named: "istart") ?? NSApp.applicationIconImage!
            icon.size = NSSize(width: 21, height: 21)
            button.image = icon
            button.toolTip = "iStart"
            button.target = self
            button.action = #selector(toggle)
        }
        panel = MenuPanel(contentRect: NSRect(x: 0, y: 0, width: 744, height: 514),
                          styleMask: [.borderless], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.isReleasedWhenClosed = false
        panel.level = .floating
        panel.hidesOnDeactivate = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .transient]
        panel.contentView = NSHostingView(rootView: MenuView(model: model))
        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] event in
            self?.handle(event) == true ? nil : event
        }
        var type = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        let installed = InstallEventHandler(GetApplicationEventTarget(), { _, _, context in
            guard let context else { return OSStatus(eventNotHandledErr) }
            Unmanaged<AppDelegate>.fromOpaque(context).takeUnretainedValue().toggle()
            return noErr
        }, 1, &type, Unmanaged.passUnretained(self).toOpaque(), nil)
        if installed == noErr { registerHotKey() }
        if testing {
            runUITest(root: root)
            return
        }
        NSWorkspace.shared.notificationCenter.addObserver(model!, selector: #selector(Launcher.activated(_:)),
            name: NSWorkspace.didActivateApplicationNotification, object: nil)
        model.refresh()
        if NSAppleEventManager.shared().currentAppleEvent?.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue != keyAELaunchedAsLogInItem {
            show()
        }
    }

    private func registerHotKey() {
        if let hotKey { UnregisterEventHotKey(hotKey); self.hotKey = nil }
        model.shortcutName = ""
        guard model.library.shortcut else { return }
        let id = EventHotKeyID(signature: 0x69537472, id: 1)
        for (modifiers, name) in [(optionKey, "⌥ Space"), (optionKey | controlKey, "⌃⌥ Space")] {
            if RegisterEventHotKey(UInt32(kVK_Space), UInt32(modifiers), id, GetApplicationEventTarget(), 0, &hotKey) == noErr {
                model.shortcutName = name
                break
            }
        }
    }

    @objc private func toggle() {
        guard !model.presentingDialog else { return }
        if panel.isVisible { hide() } else { show() }
    }

    private func show() {
        let button = status.button
        let screen = button?.window?.screen ?? NSScreen.main
        if let frame = screen?.visibleFrame {
            let center = button?.window?.frame.midX ?? frame.midX
            let x = max(frame.minX + 6, min(center - panel.frame.width / 2, frame.maxX - panel.frame.width - 6))
            panel.setFrameTopLeftPoint(NSPoint(x: x, y: frame.maxY - 6))
        }
        if !testing && Date().timeIntervalSince(model.refreshed ?? .distantPast) > 300 { model.refresh() }
        NSApp.activate(ignoringOtherApps: true)
        panel.makeKeyAndOrderFront(nil)
        model.focusSearch()
    }

    private func hide() {
        panel.orderOut(nil)
        model.settings = false
        model.query = ""
        model.message = ""
    }

    func applicationDidResignActive(_ notification: Notification) {
        if !testing, let model, !model.presentingDialog { hide() }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if panel != nil && !model.presentingDialog { show() }
        return true
    }

    func applicationWillTerminate(_ notification: Notification) {
        if let hotKey { UnregisterEventHotKey(hotKey) }
        if let keyMonitor { NSEvent.removeMonitor(keyMonitor) }
    }

    private func handle(_ event: NSEvent) -> Bool {
        guard panel.isKeyWindow, !model.presentingDialog,
              (panel.firstResponder as? NSTextView)?.hasMarkedText() != true else { return false }
        let flags = event.modifierFlags.intersection([.command, .control, .option, .shift])
        if flags == .command {
            let key = event.charactersIgnoringModifiers ?? ""
            switch key {
            case "q": NSApp.terminate(nil)
            case "w": hide()
            case ",": model.settings.toggle(); model.focusSearch()
            case "r": model.refresh()
            case "f": model.settings = false; model.focusSearch()
            default:
                guard let number = Int(key), let section = SectionID(rawValue: number - 1) else { return false }
                model.section = section
            }
            return true
        }
        guard flags.isEmpty else { return false }
        if event.keyCode == UInt16(kVK_Escape) {
            if model.settings { model.settings = false; model.focusSearch() }
            else if !model.query.isEmpty { model.query = "" }
            else { hide() }
            return true
        }
        guard !model.settings else { return false }
        switch Int(event.keyCode) {
        case kVK_UpArrow: model.move(model.query.isEmpty ? -model.columns : -1)
        case kVK_DownArrow: model.move(model.query.isEmpty ? model.columns : 1)
        case kVK_LeftArrow where model.query.isEmpty: model.move(-1)
        case kVK_RightArrow where model.query.isEmpty: model.move(1)
        case kVK_Return, kVK_ANSI_KeypadEnter: model.openSelected()
        default: return false
        }
        return true
    }

    // Render only the isolated test window, never capture a user's desktop.
    private func runUITest(root: URL) {
        model.library.language = .zh
        model.library.allApps = true
        precondition(hotKey != nil && !model.shortcutName.isEmpty)
        model.library.shortcut = false
        precondition(hotKey == nil && model.shortcutName.isEmpty)
        model.library.shortcut = true
        precondition(hotKey != nil && !model.shortcutName.isEmpty)
        print("iStart hotkey registration passed: \(model.shortcutName)")
        model.refresh()
        show()
        var attempts = 0
        func take(_ name: String) {
            let view = panel.contentView!
            view.layoutSubtreeIfNeeded()
            let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds)!
            view.cacheDisplay(in: view.bounds, to: rep)
            let data = rep.representation(using: .png, properties: [:])!
            precondition(data.count > 8000 && view.bounds.width == 744 && view.bounds.height == 514)
            try! data.write(to: URL(fileURLWithPath: name + ".png"), options: .withoutOverwriting)
        }
        func check() {
            if model.refreshing {
                attempts += 1
                precondition(attempts < 100)
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.2, execute: check)
                return
            }
            // Publishing the rows and SwiftUI drawing the grid happen on separate passes.
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.6, execute: checkGrid)
        }
        func checkGrid() {
            precondition(panel.isVisible && model.rows.count > 5 && panel.isKeyWindow)
            take("apps-zh")
            model.move(1)
            precondition(model.selected == 1)
            model.query = "com.apple."
            precondition(!model.rows.isEmpty && model.selected == 0)
            toggle()
            precondition(!panel.isVisible && model.query.isEmpty)
            toggle()
            precondition(model.add([URL(string: "https://example.org/path")!]))
            precondition(model.section == .websites && model.rows.count == 1)
            model.library.hidden.insert(model.rows[0].id)
            precondition(model.rows.isEmpty)
            model.library.hidden.removeAll()
            precondition(model.rows.count == 1)
            precondition(model.add([root]))
            precondition(model.section == .folders && model.rows.contains { $0.url.path == root.standardizedFileURL.path })
            model.section = .mac
            model.library.sidebar = false
            model.library.language = .en
            precondition(model.message.isEmpty && model.rows.contains { $0.title == "System Settings" })
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                take("mac-en")
                self.model.settings = true
                self.model.library.language = .zh
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.5) {
                    take("settings-zh")
                    try? FileManager.default.removeItem(at: root)
                    print("iStart UI checks passed")
                    NSApp.terminate(nil)
                }
            }
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.7, execute: check)
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
