import SwiftUI

@MainActor @Observable
final class BrowserWelcome {
    var spaces = [BrowserSpace()]
    var selected: UUID?
    var blocking = true

    var customized: Bool {
        guard spaces.count == 1, let space = spaces.first else { return true }
        return space != BrowserSpace(id: space.id)
    }
}

struct BrowserSetupView: View {
    enum Field: Hashable {
        case name(UUID), website
    }

    let store: BrowserStore
    var welcome: BrowserWelcome?
    @State private var imported: BrowserImport?
    @State private var excluded = Set<UUID>()
    @State private var importSelection: UUID?
    @State private var showingIntroduction = true
    @State private var ready: Bool?
    @State private var retry = 0
    @State private var choosingFile = false
    @State private var source: URL?
    @State private var error: String?
    @FocusState private var editing: Field?

    private var spaces: [BrowserSpace] { (welcome?.spaces ?? []) + (imported?.spaces ?? []) }
    private var included: [BrowserSpace] { (imported?.spaces ?? []).filter { !excluded.contains($0.id) } }
    private var selected: UUID? {
        get { imported == nil ? welcome?.selected : importSelection }
        nonmutating set {
            if imported == nil { welcome?.selected = newValue } else { importSelection = newValue }
        }
    }
    private var preview: BrowserSpace? { spaces.first { $0.id == selected } ?? spaces.first }
    private var showsPreview: Bool {
        imported != nil || !showingIntroduction || editing != nil || selected != nil || welcome?.customized == true
    }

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
                ScrollView {
                    VStack(alignment: .leading, spacing: 24) {
                        if let imported {
                            review(imported)
                        } else {
                            introduction
                                .onScrollVisibilityChange { showingIntroduction = $0 }
                        }
                        if let welcome {
                            Divider()
                            spaceEditor(welcome)
                            if let favorites {
                                Divider()
                                BrowserSetupPins(space: favorites, editing: $editing).id(favorites.wrappedValue.id)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(6)
                }
                .scrollBounceBehavior(.basedOnSize)
                Divider()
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
                    .disabled(source != nil || (imported != nil && included.isEmpty))
                } else if source == nil {
                    Button("Cancel") { store.importPresented = false }.keyboardShortcut(.cancelAction)
                }
            }
            .padding(.horizontal, welcome == nil ? SidebarGeometry.contentInset : 18)
            .padding(.bottom, 14)
            .padding(.top, welcome == nil ? 16 : SidebarGeometry.titlebarHeight + 8)
            .frame(width: welcome == nil ? store.sidebarWidth : 352)
            .modifier(BrowserSidebarPanel())

            Group {
                if let preview, showsPreview {
                    VStack(spacing: 12) {
                        Text(excluded.contains(preview.id) ? "Excluded from import" : "Sidebar preview")
                            .font(.callout.weight(.medium)).foregroundStyle(.secondary)
                        BrowserSetupPreview(spaces: spaces, space: preview) {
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
        .onChange(of: editing) {
            if case .name(let id) = editing { selected = id }
        }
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
                editing = nil
                if let welcome, !welcome.customized { welcome.spaces.removeAll() }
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
                if welcome != nil {
                    Text("Customize your sidebar or start browsing now.").foregroundStyle(.secondary)
                } else {
                    Text("Choose Arc’s StorableSidebar.json or an HTML bookmarks export to preview new Spaces.")
                        .foregroundStyle(.secondary)
                }
            }
            if source != nil {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Reading file…")
                    Button("Stop") { source = nil }.keyboardShortcut(.cancelAction)
                }
            } else {
                VStack(spacing: 8) {
                    if let arc = Self.arc {
                        importButton("Import from Arc", "rectangle.split.2x1") { source = arc }
                    }
                    importButton("Import bookmarks", "square.and.arrow.down") { choosingFile = true }
                }
            }
        }
    }

    private func importButton(_ label: String, _ symbol: String, action: @escaping () -> Void) -> some View {
        Button {
            error = nil
            editing = nil
            action()
        } label: {
            Label(label, systemImage: symbol)
                .fontWeight(.medium)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 12).frame(minHeight: 38)
        }.buttonStyle(BrowserChromeButtonStyle(controlSize: nil, showsRestingFill: true))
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
                        .focused($editing, equals: .name(id)).controlSize(.large)
                        .onSubmit { editing = nil }
                    if welcome.spaces.count > 1 || imported != nil {
                        Button("Remove Space", systemImage: "minus.circle") {
                            welcome.spaces.removeAll { $0.id == id }
                            if selected == id { selected = welcome.spaces.first?.id ?? included.first?.id }
                        }.labelStyle(.iconOnly).buttonStyle(.plain)
                    }
                }
            }
            let work = spaces.count == 1 && spaces.first?.name != "Work"
            Button(work ? "Add Work Space" : "Add Space", systemImage: "plus") {
                let space = BrowserSpace(name: work ? "Work" : "Space \(spaces.count + 1)")
                welcome.spaces.append(space)
                editing = .name(space.id)
            }
            .controlSize(.large)
            .disabled(welcome.spaces.count + included.count >= BrowserSession.maximumSpaceCount)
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
            if let welcome, !welcome.spaces.isEmpty {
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
            Button("Remove import") {
                error = nil
                editing = nil
                imported = nil
                importSelection = nil
                excluded.removeAll()
                if let welcome, welcome.spaces.isEmpty { welcome.spaces = [BrowserSpace()] }
            }.keyboardShortcut(.cancelAction)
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

    private var favorites: Binding<BrowserSpace>? {
        guard let space = preview, !excluded.contains(space.id) else { return nil }
        let local = welcome?.spaces.contains { $0.id == space.id } == true
        guard local || imported?.hasFavorites == false else { return nil }
        return Binding {
            spaces.first { $0.id == space.id } ?? space
        } set: { updated in
            if let index = welcome?.spaces.firstIndex(where: { $0.id == space.id }) {
                welcome?.spaces[index] = updated
            } else if let index = imported?.spaces.firstIndex(where: { $0.id == space.id }) {
                imported?.spaces[index] = updated
            }
        }
    }

    private func finish() {
        do { try store.finishSetup(importing: imported == nil ? nil : included, selection: importSelection) }
        catch { self.error = error.localizedDescription }
    }
}
