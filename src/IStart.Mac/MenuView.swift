import SwiftUI

struct MenuView: View {
    @ObservedObject var model: Launcher
    @FocusState private var searching: Bool
    @State private var hover: String?
    private let blue = Color(red: 0.14, green: 0.41, blue: 0.93)
    private var side: Bool { model.library.sidebar }
    private var zh: Bool { model.zh }

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 12) {
                HStack(spacing: 7) {
                    Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 35, height: 35)
                    Text("iStart").font(.system(size: 20, weight: .semibold))
                }.frame(width: side ? 133 : 103, alignment: .leading)
                if model.settings {
                    Text(model.t("设置", "Settings")).font(.title3.bold())
                    Spacer()
                    Button(model.t("完成", "Done")) { model.settings = false; model.focusSearch() }
                        .buttonStyle(.borderedProminent)
                } else {
                    searchField
                    tool("scissors", model.t("系统截屏", "Screenshot"), model.screenshot)
                    tool("gearshape", model.t("设置", "Settings") + "  ⌘,") { model.settings = true }
                }
            }.padding(.horizontal, 18).frame(height: 64)

            if model.settings {
                SettingsView(model: model)
            } else if side {
                HStack(spacing: 10) {
                    VStack(spacing: 6) {
                        navigation
                        Spacer()
                    }.frame(width: 136).padding(.top, 8)
                    content
                }.padding(.horizontal, 14)
            } else {
                HStack(spacing: 6) { navigation }.padding(.horizontal, 14).padding(.bottom, 10)
                content.padding(.horizontal, 14)
            }
            footer
        }
        .frame(width: 744, height: 514)
        .background(LinearGradient(colors: [blue.opacity(0.08), Color.purple.opacity(0.04)],
                                   startPoint: .topLeading, endPoint: .bottomTrailing))
        .background(Color(nsColor: .windowBackgroundColor))
        .clipShape(RoundedRectangle(cornerRadius: 18))
        .overlay(RoundedRectangle(cornerRadius: 18).strokeBorder(.primary.opacity(0.12)))
        .tint(blue)
        .dropDestination(for: URL.self) { urls, _ in model.add(urls) }
        .onChange(of: model.focusID) { _ in
            DispatchQueue.main.async { searching = true }
        }
        .onAppear { searching = true }
    }

    private var searchField: some View {
        HStack(spacing: 9) {
            Image(systemName: "magnifyingglass").foregroundColor(searching ? blue : .secondary)
            TextField(model.t("搜索", "Search ") + model.section.title(zh), text: $model.query)
                .textFieldStyle(.plain)
                .focused($searching)
                .onSubmit(model.openSelected)
            if !model.query.isEmpty {
                Button { model.query = ""; searching = true } label: { Image(systemName: "xmark.circle.fill") }
                    .buttonStyle(.plain).foregroundStyle(.secondary)
            } else { Text("⌘F").font(.caption).foregroundStyle(.secondary) }
        }
        .padding(.horizontal, 13).frame(height: 36)
        .background(Color(nsColor: .textBackgroundColor), in: RoundedRectangle(cornerRadius: 11))
        .overlay(RoundedRectangle(cornerRadius: 11).stroke(searching ? blue.opacity(0.65) : Color.secondary.opacity(0.2)))
    }

    private var navigation: some View {
        ForEach(SectionID.allCases, id: \.self) { section in
            let active = section == model.section
            Button {
                model.section = section
            } label: {
                HStack(spacing: 8) {
                    Image(systemName: section.symbol).font(.system(size: 15)).frame(width: 20)
                    Text(section.title(zh)).fontWeight(active ? .semibold : .regular).lineLimit(1)
                    if side { Spacer(minLength: 0) }
                }
                .padding(.horizontal, 10).frame(maxWidth: .infinity).frame(height: side ? 39 : 32)
                .foregroundColor(active ? Color.white : .primary)
                .background(active ? blue : Color.clear, in: RoundedRectangle(cornerRadius: 10))
                .contentShape(Rectangle())
            }.buttonStyle(.plain).help("⌘\(section.rawValue + 1)")
        }
    }

    private func tool(_ icon: String, _ title: String, _ action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: icon).font(.system(size: 15, weight: .medium)).frame(width: 26, height: 28)
                .contentShape(Rectangle())
        }.buttonStyle(.plain).help(title).accessibilityLabel(title)
    }

    private var content: some View {
        VStack(spacing: 0) {
            HStack(spacing: 10) {
                Text(model.section.title(zh)).font(.system(size: 16, weight: .semibold))
                Text("\(model.rows.count)").font(.callout).foregroundStyle(.secondary)
                Spacer()
                if [.apps, .folders, .websites].contains(model.section) && model.query.isEmpty {
                    sorting
                }
                if ![.mac, .files].contains(model.section) {
                    tool(model.library.list ? "square.grid.2x2" : "list.bullet",
                         model.library.list ? model.t("图标", "Grid") : model.t("列表", "List")) {
                        model.library.list.toggle()
                    }
                }
                if model.section != .mac {
                    Button {
                        if model.section == .websites { model.enterWebsite() }
                        else { model.chooseItems() }
                    } label: {
                        Label(model.t("添加", "Add"), systemImage: "plus")
                    }.buttonStyle(.borderedProminent)
                }
            }.padding(.horizontal, 18).frame(height: 54)
            if model.rows.isEmpty { emptyState }
            else { results }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 14))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(.primary.opacity(0.06)))
    }

    private var sorting: some View {
        let choice = model.section == .apps ? $model.library.allApps :
            (model.section == .folders ? $model.library.recentFolders : $model.library.recentWebsites)
        return Picker("", selection: choice) {
            Text(model.t("常用", "Frequent")).tag(false)
            Text(model.section == .apps ? model.t("全部", "All") : model.t("最近", "Recent")).tag(true)
        }.pickerStyle(.segmented).labelsHidden().frame(width: zh ? 112 : 150)
    }

    private var emptyState: some View {
        VStack(spacing: 13) {
            if model.refreshing { ProgressView().controlSize(.small) }
            else {
                Image(systemName: model.query.isEmpty ? model.section.symbol : "magnifyingglass")
                    .font(.system(size: 32, weight: .light)).foregroundColor(blue)
                if !model.query.isEmpty {
                    Text(model.t("未找到匹配的项目", "No matching items"))
                } else if model.section == .apps && !model.library.allApps {
                    Text(model.t("在这里显示常用和手动添加的软件", "Your frequently used and saved apps appear here"))
                    Button(model.t("查看全部软件", "Browse All Apps")) { model.library.allApps = true }
                } else if model.section == .websites {
                    Text(model.t("添加网址，或在设置中开启浏览器历史", "Add a website or enable browser history in Settings"))
                } else {
                    Text(model.t("拖入文件或文件夹，或点击上方的“添加”", "Drop files or folders here, or click Add above"))
                }
            }
        }.foregroundStyle(.secondary).frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var results: some View {
        ScrollViewReader { scroll in
            ScrollView {
                LazyVGrid(columns: Array(repeating: GridItem(.flexible(), spacing: 5), count: model.columns),
                          spacing: model.columns == 1 ? 2 : 6) {
                    ForEach(Array(model.rows.enumerated()), id: \.element.id) { index, row in
                        cell(row, index: index).id(index)
                    }
                }.padding(.horizontal, 12).padding(.bottom, 10)
            }
            .onChange(of: model.selected) { scroll.scrollTo($0) }
            .onChange(of: model.query) { _ in scroll.scrollTo(0, anchor: .top) }
            .onChange(of: model.section) { _ in scroll.scrollTo(0, anchor: .top) }
        }.padding(.bottom, 8)
    }

    private func cell(_ entry: Entry, index: Int) -> some View {
        let chosen = model.selected == index
        let background = chosen ? blue.opacity(0.13) : (hover == entry.id ? Color.secondary.opacity(0.1) : .clear)
        return Button {
            model.open(entry)
        } label: {
            Group {
                if model.columns == 1 {
                    HStack(spacing: 12) {
                        icon(entry, size: 30)
                        VStack(alignment: .leading, spacing: 2) {
                            Text(entry.title).lineLimit(1).truncationMode(.middle)
                            Text(entry.subtitle).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
                        }
                        Spacer()
                        if entry.last != .distantPast {
                            Text(entry.last, style: .relative).font(.caption).foregroundStyle(.secondary)
                        }
                        if chosen { Image(systemName: "return").foregroundColor(blue) }
                    }.padding(.horizontal, 10).frame(height: 48)
                } else {
                    VStack(spacing: 6) {
                        icon(entry, size: 44)
                        Text(entry.title).font(.system(size: 12)).lineLimit(1).truncationMode(.middle)
                    }.frame(maxWidth: .infinity).frame(height: 80)
                }
            }
            .background(background, in: RoundedRectangle(cornerRadius: 10))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(entry.id + (entry.count > 0 ? " · \(entry.count)" : ""))
        .onHover { inside in
            if inside { hover = entry.id }
            else if hover == entry.id { hover = nil }
        }
        .contextMenu {
            Button(model.t("打开", "Open")) { model.open(entry) }
            if entry.url.isFileURL {
                Button(model.t("在访达中显示", "Show in Finder")) {
                    NSWorkspace.shared.activateFileViewerSelecting([entry.url])
                }
            }
            if entry.section != .mac {
                if !entry.saved {
                    Button(model.t("添加到我的入口", "Save Shortcut")) { model.library.remember(entry, adding: true) }
                } else {
                    Button(model.t("移除已添加入口", "Remove Shortcut")) { model.library.items.removeValue(forKey: entry.id) }
                }
                Button(model.t("隐藏", "Hide")) { model.library.hidden.insert(entry.id) }
            }
        }
    }

    @ViewBuilder private func icon(_ entry: Entry, size: CGFloat) -> some View {
        if entry.url.isFileURL {
            Image(nsImage: NSWorkspace.shared.icon(forFile: entry.url.path)).resizable().frame(width: size, height: size)
        } else {
            Image(systemName: "globe").font(.system(size: size * 0.62)).foregroundColor(blue)
                .frame(width: size, height: size).background(blue.opacity(0.1), in: Circle())
        }
    }

    private var footer: some View {
        HStack(spacing: 10) {
            if !model.warning.isEmpty {
                Text(model.warning).foregroundStyle(.secondary).lineLimit(1).help(model.warning)
            } else if !model.shortcutName.isEmpty {
                Text(model.shortcutName).fontWeight(.medium).foregroundStyle(.secondary)
                Text(model.t("唤起", "Toggle")).foregroundStyle(.secondary)
            }
            Spacer()
            if !model.settings {
                Text(model.t("↑↓ 选择    ↩ 打开    esc 收起", "↑↓ Select    ↩ Open    esc Hide")).foregroundStyle(.secondary)
            }
            Spacer()
            if let date = model.refreshed {
                Text(date, style: .time).foregroundStyle(.secondary)
            }
            tool("arrow.clockwise", model.t("刷新", "Refresh") + "  ⌘R", model.refresh)
            Divider().frame(height: 14)
            tool("power", model.t("退出 iStart", "Quit iStart") + "  ⌘Q") { NSApp.terminate(nil) }
        }.font(.caption).padding(.horizontal, 20).frame(height: 44)
    }
}

private struct SettingsView: View {
    @ObservedObject var model: Launcher

    var body: some View {
        Form {
            Section {
                Picker(model.t("界面语言", "Language"), selection: $model.library.language) {
                    Text(model.t("跟随系统", "System")).tag(Language.system)
                    Text("简体中文").tag(Language.zh)
                    Text("English").tag(Language.en)
                }
                Picker(model.t("导航布局", "Navigation"), selection: $model.library.sidebar) {
                    Text(model.t("侧边栏", "Sidebar")).tag(true)
                    Text(model.t("顶部", "Top")).tag(false)
                }
                Toggle(model.t("登录时启动", "Open at login"),
                       isOn: Binding(get: { model.loginEnabled }, set: model.setLogin))
                Toggle(model.t("全局快捷键", "Global shortcut") + "  " + model.shortcutName, isOn: $model.library.shortcut)
            }
            Section(model.t("本机活动", "Local activity")) {
                Toggle(model.t("统计 iStart 运行期间的软件切换", "Count app switches while iStart runs"),
                       isOn: $model.library.trackApps)
                Toggle(model.t("从聚焦补充最近文件（桌面、下载和文稿）", "Include Spotlight files from Desktop, Downloads and Documents"),
                       isOn: $model.library.spotlight)
                Toggle(model.t("读取 Chrome 和 Edge 默认用户的网站历史", "Read Chrome and Edge history from default profiles"),
                       isOn: $model.library.browser)
                HStack {
                    Button(model.t("恢复隐藏项目", "Restore hidden items") + " (\(model.library.hidden.count))") {
                        model.library.hidden.removeAll()
                    }.disabled(model.library.hidden.isEmpty)
                    Button(model.t("清除 iStart 使用记录", "Clear iStart activity"), action: model.clearHistory)
                    Spacer()
                    let info = Bundle.main.infoDictionary
                    let version = info?["CFBundleShortVersionString"] as? String ?? ""
                    let build = info?["CFBundleVersion"] as? String ?? ""
                    Text("iStart for Mac · \(version)-preview.\(build)")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
        }.formStyle(.grouped)
    }
}
