import SwiftUI

@MainActor @Observable
final class BrowserWelcome {
    var spaces = [BrowserSpace()]
    var selected: UUID?
    var blocking = true

    var customized: Bool {
        spaces.count != 1 || spaces[0] != BrowserSpace(id: spaces[0].id)
    }
}

struct BrowserSetupView: View {
    private enum Panel { case spaces, favorites, review }

    let store: BrowserStore
    var welcome: BrowserWelcome?
    @State private var path: [Panel] = []
    @State private var imported: BrowserImport?
    @State private var excluded = Set<UUID>()
    @State private var importSelection: UUID?
    @State private var ready: Bool?
    @State private var retry = 0
    @State private var choosingFile = false
    @State private var source: URL?
    @State private var error: String?
    @FocusState private var editing: UUID?

    private var spaces: [BrowserSpace] { imported?.spaces ?? welcome?.spaces ?? [] }
    private var included: [BrowserSpace] { spaces.filter { !excluded.contains($0.id) } }
    private var selected: UUID? {
        get { imported == nil ? welcome?.selected : importSelection }
        nonmutating set {
            if imported == nil { welcome?.selected = newValue } else { importSelection = newValue }
        }
    }
    private var preview: BrowserSpace? { spaces.first { $0.id == selected } ?? spaces.first }
    private static let arc: URL? = {
        guard ProcessInfo.processInfo.environment["BROWSER_REVIEW_DATA_DIRECTORY"] == nil,
            let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
        else { return nil }
        let url = base.appendingPathComponent("Arc/StorableSidebar.json")
        return FileManager.default.isReadableFile(atPath: url.path) ? url : nil
    }()

    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 12) {
                if !path.isEmpty {
                    Button("Back", systemImage: "chevron.left", action: back)
                        .buttonStyle(.plain).foregroundStyle(.secondary)
                        .keyboardShortcut(.cancelAction).padding(.horizontal, 4)
                }
                ScrollView {
                    VStack(alignment: .leading, spacing: 16) {
                        switch path.last {
                        case .spaces:
                            if let welcome { spaceEditor(welcome) }
                        case .favorites:
                            if let preview {
                                BrowserSetupPins(
                                    space: Binding(get: { self.preview ?? preview }, set: { updateSpace($0) }),
                                    editing: $editing
                                ).id(preview.id)
                            }
                        case .review:
                            if let imported { review(imported) }
                        case nil:
                            introduction
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(4)
                }
                .id(path.last)
                if let error {
                    Text(error).foregroundStyle(.red).fixedSize(horizontal: false, vertical: true)
                        .accessibilityLabel("Setup error. \(error)")
                }
                if let welcome { protection(welcome) }
                if welcome != nil || imported != nil {
                    Button(action: finish) {
                        Group {
                            if imported != nil {
                                Text("Import ^[\(included.count) Space](inflect: true)")
                            } else {
                                Text("Start browsing")
                            }
                        }
                        .fontWeight(.medium).frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.borderedProminent).controlSize(.large)
                    .keyboardShortcut(editing == nil ? .defaultAction : nil)
                    .disabled(included.isEmpty || source != nil)
                } else if source == nil {
                    Button("Cancel") { store.importPresented = false }.keyboardShortcut(.cancelAction)
                }
            }
            .padding(.horizontal, SidebarGeometry.contentInset)
            .padding(.bottom, 14)
            .padding(.top, welcome == nil ? 16 : SidebarGeometry.titlebarHeight + 8)
            .frame(width: store.sidebarWidth)
            .modifier(BrowserSidebarPanel())

            Group {
                if let preview, !path.isEmpty || welcome?.customized == true {
                    VStack(spacing: 12) {
                        Text(excluded.contains(preview.id) ? "Excluded from import" : "Sidebar preview")
                            .font(.callout.weight(.medium)).foregroundStyle(.secondary)
                        BrowserSetupPreview(spaces: path.last == .favorites ? included : spaces, space: preview) {
                            editing = nil
                            selected = $0
                        }
                    }
                    .frame(maxWidth: store.sidebarWidth, maxHeight: 440)
                } else {
                    VStack(spacing: 16) {
                        Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 84, height: 84)
                        if welcome != nil {
                            Button(action: finish) {
                                HStack(spacing: 8) {
                                    Text("⌘T").fontWeight(.medium).padding(.horizontal, 6).padding(.vertical, 3)
                                        .background(BrowserBrandTheme.surface, in: RoundedRectangle(cornerRadius: 6))
                                    Text("Open a new tab").foregroundStyle(.secondary)
                                }
                            }.buttonStyle(.plain).disabled(source != nil)
                        }
                    }
                }
            }
            .padding(24)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(BrowserBrandTheme.canvas)
        .onChange(of: editing) { if let editing { selected = editing } }
        .fileImporter(isPresented: $choosingFile, allowedContentTypes: [.html, .json]) { result in
            do { source = try result.get() }
            catch { self.error = error.localizedDescription }
        }
        .task(id: source) {
            guard let source else { return }
            error = nil
            do {
                let result = try await BrowserImport.read(source)
                try Task.checkCancellation()
                imported = result
                importSelection = result.spaces.first?.id
                path.append(.review)
            } catch {
                guard !Task.isCancelled else { return }
                self.error = error.localizedDescription
            }
            self.source = nil
        }
        .task(id: retry) {
            guard welcome != nil else { return }
            ready = nil
            do {
                try await store.contentBlocker(for: store.activeSpace.id).setEnabled(true)?.value
                ready = true
            } catch { ready = false }
        }
    }

    private var introduction: some View {
        VStack(alignment: .leading, spacing: 18) {
            VStack(alignment: .leading, spacing: 6) {
                Text(welcome == nil ? "Import into Browser" : "Welcome to Browser").font(.title.bold())
                Group {
                    if let welcome {
                        if welcome.customized {
                            Text("^[\(welcome.spaces.count) Space](inflect: true) · ^[\(welcome.spaces.reduce(0) { $0 + $1.tabs.count }) favorite](inflect: true)")
                        } else {
                            Text("Your Personal Space is ready. You can add more Spaces anytime.")
                        }
                    } else {
                        Text("Choose Arc’s StorableSidebar.json or an HTML bookmarks export to preview new Spaces.")
                    }
                }.foregroundStyle(.secondary)
            }
            if source != nil {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Reading file…")
                    Button("Stop") { source = nil }.keyboardShortcut(.cancelAction)
                }
            } else {
                VStack(spacing: 3) {
                    if let arc = Self.arc {
                        row("Import from Arc", "rectangle.split.2x1") { source = arc }
                    }
                    row(Self.arc == nil ? "Import bookmarks or Arc…" : "Choose a file…", "square.and.arrow.down") {
                        choosingFile = true
                    }
                    if welcome != nil {
                        row("Set up Spaces", "square.stack") { path.append(.spaces) }
                        row("Choose favorites", "pin") { path.append(.favorites) }
                    }
                }
            }
        }
    }

    private func row(_ label: String, _ symbol: String, action: @escaping () -> Void) -> some View {
        Button {
            error = nil
            action()
        } label: {
            HStack(spacing: 10) {
                Image(systemName: symbol).frame(width: 18)
                Text(label).fontWeight(.medium)
                Spacer(minLength: 0)
                Image(systemName: "chevron.right").font(.caption).foregroundStyle(.secondary)
            }
            .padding(.horizontal, 8).frame(minHeight: 38)
        }.buttonStyle(BrowserChromeButtonStyle(controlSize: nil))
    }

    private func spaceEditor(_ welcome: BrowserWelcome) -> some View {
        @Bindable var welcome = welcome
        return VStack(alignment: .leading, spacing: 12) {
            Text("Your Spaces").font(.title.bold())
            Text("Each Space keeps its own tabs and sign-ins.").foregroundStyle(.secondary)
            ForEach($welcome.spaces) { $space in
                let id = space.id
                HStack {
                    TextField("Space name", text: $space.name)
                        .focused($editing, equals: id).controlSize(.large)
                        .onSubmit { editing = nil }
                    if welcome.spaces.count > 1 {
                        Button("Remove Space", systemImage: "minus.circle") {
                            welcome.spaces.removeAll { $0.id == id }
                            if selected == id { selected = welcome.spaces.first?.id }
                        }.labelStyle(.iconOnly).buttonStyle(.plain)
                    }
                }
            }
            let work = welcome.spaces.count == 1 && welcome.spaces[0].name != "Work"
            Button(work ? "Add Work Space" : "Add Space", systemImage: "plus") {
                let space = BrowserSpace(name: work ? "Work" : "Space \(welcome.spaces.count + 1)")
                welcome.spaces.append(space)
                editing = space.id
            }.disabled(welcome.spaces.count >= BrowserSession.maximumSpaceCount)
            row("Choose favorites", "pin") { path.append(.favorites) }
        }
    }

    private func review(_ result: BrowserImport) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(result.isBookmarks ? "Import bookmarks" : "Import from Arc").font(.title.bold())
            if result.isBookmarks {
                Text("Your bookmarks and folders will appear in Saved in a new Space.").foregroundStyle(.secondary)
            } else {
                Text("The first \(BrowserSpace.maximumPinnedTabCount) favorites become pins. Other favorites and pinned tabs go to Saved. You’ll sign in again.")
                    .foregroundStyle(.secondary)
            }
            if welcome?.customized == true {
                Text("These will be added alongside the Spaces you set up.").foregroundStyle(.secondary)
            }
            ForEach(result.spaces) { space in
                HStack {
                    if result.spaces.count > 1 {
                        Toggle("Include \(space.name)", isOn: Binding(
                            get: { !excluded.contains(space.id) },
                            set: { include in
                                if include {
                                    excluded.remove(space.id)
                                    selected = space.id
                                } else {
                                    excluded.insert(space.id)
                                    if selected == space.id { selected = included.first?.id ?? space.id }
                                }
                            })).labelsHidden()
                    }
                    Button {
                        selected = space.id
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(space.name).lineLimit(1).fontWeight(preview?.id == space.id ? .semibold : .regular)
                            Text("^[\(space.tabs.count) tab](inflect: true) · ^[\(space.folders.count) folder](inflect: true)")
                                .font(.callout).foregroundStyle(.secondary)
                        }.frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
                .padding(7)
                .background(preview?.id == space.id ? Color.primary.opacity(0.07) : .clear, in: RoundedRectangle(cornerRadius: 9))
            }
            if result.skipped > 0 { Text("Skipped ^[\(result.skipped) unsupported link](inflect: true).").foregroundStyle(.secondary) }
            if welcome != nil && !included.isEmpty && !result.hasFavorites {
                row("Choose favorites", "pin") {
                    if let selected, excluded.contains(selected) { self.selected = included.first?.id }
                    path.append(.favorites)
                }
            }
        }
    }

    private func protection(_ welcome: BrowserWelcome) -> some View {
        @Bindable var welcome = welcome
        return HStack {
            Image(systemName: welcome.blocking ? "checkmark.shield" : "shield").font(.title3)
            VStack(alignment: .leading, spacing: 3) {
                Text("Block ads and trackers").fontWeight(.medium)
                if welcome.blocking {
                    if ready == false {
                        HStack {
                            Text("Filters unavailable")
                            Button("Retry") { retry += 1 }.buttonStyle(.link)
                        }.font(.callout)
                    } else {
                        Text(ready == true ? "Filters ready" : "Preparing filters…").foregroundStyle(.secondary).font(.callout)
                    }
                }
            }
            Spacer(minLength: 0)
            Toggle("Block ads and trackers", isOn: $welcome.blocking).labelsHidden().toggleStyle(.switch)
        }.padding(.horizontal, 4)
    }

    private func updateSpace(_ space: BrowserSpace) {
        guard let index = spaces.firstIndex(where: { $0.id == space.id }) else { return }
        if imported != nil { imported?.spaces[index] = space } else { welcome?.spaces[index] = space }
    }

    private func back() {
        error = nil
        if path.popLast() == .review {
            imported = nil
            importSelection = nil
            excluded.removeAll()
        }
    }

    private func finish() {
        do { try store.finishSetup(importing: imported == nil ? nil : included, selection: importSelection) }
        catch { self.error = error.localizedDescription }
    }
}
