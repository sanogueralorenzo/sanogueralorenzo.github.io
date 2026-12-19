import SwiftUI

struct BrowserSetupField: View {
    let title: String
    @Binding var text: String
    let field: BrowserSetupView.Field
    let editing: FocusState<BrowserSetupView.Field?>.Binding

    var body: some View {
        let shape = RoundedRectangle(cornerRadius: BrowserRadius.compact)
        TextField(title, text: $text)
            .textFieldStyle(.plain)
            .focused(editing, equals: field)
            .padding(.horizontal, 10)
            .frame(minHeight: 32)
            .background {
                shape.fill(.quaternary)
                    .onTapGesture { editing.wrappedValue = field }
            }
            .overlay {
                if editing.wrappedValue == field {
                    shape.strokeBorder(.primary.opacity(0.4), lineWidth: 1).allowsHitTesting(false)
                }
            }
    }
}

struct BrowserSetupView: View {
    enum Field: Hashable {
        case name(UUID), website
    }

    private typealias Section = BrowserSetupDraft.Section
    @Bindable var store: BrowserStore
    @Binding private var draft: BrowserSetupDraft
    @State private var ready: Bool?
    @State private var retry = 0
    @State private var error: String?
    @State private var position = ScrollPosition(idType: Section.self)
    @State private var visibleSection: Section?
    @FocusState private var editing: Field?
    @Environment(\.accessibilityReduceMotion) private var reduceMotion

    init(store: BrowserStore, draft: BrowserSetupDraft) {
        self.store = store
        _draft = Binding(get: { store.setup ?? draft }, set: { if store.setup != nil { store.setup = $0 } })
    }

    private var importing: Bool { !draft.imported.isEmpty }
    private var motion: Animation? { BrowserMotion.scrollAlignment.unlessReducingMotion(reduceMotion) }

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
                sections
                Divider()
                if let error {
                    Text(error).foregroundStyle(.red).fixedSize(horizontal: false, vertical: true)
                        .accessibilityLabel("Setup error. \(error)")
                }
                if draft.isWelcome { protection }
                if draft.isWelcome || importing {
                    Button(action: finish) {
                        Group {
                            if importing {
                                Text("Import ^[\(draft.importCount) Space](inflect: true)")
                            } else {
                                Text("Start browsing")
                            }
                        }
                        .fontWeight(.medium).frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.borderedProminent).controlSize(.large)
                    .keyboardShortcut(editing == nil ? .defaultAction : nil)
                    .disabled(store.setupSource != nil || !draft.canFinish)
                } else if store.setupSource == nil {
                    Button("Cancel") { store.setup = nil }.keyboardShortcut(.cancelAction)
                }
            }
            .padding(.horizontal, draft.isWelcome ? 18 : SidebarGeometry.contentInset)
            .padding(.bottom, 14)
            .padding(.top, draft.isWelcome ? SidebarGeometry.titlebarHeight + 8 : 16)
            .frame(width: draft.isWelcome ? 352 : store.sidebarWidth)
            .modifier(BrowserSidebarPanel())

            preview
                .animation(BrowserMotion.surface.unlessReducingMotion(reduceMotion), value: draft.section)
                .animation(BrowserMotion.surface.unlessReducingMotion(reduceMotion), value: draft.selected)
                .padding(24)
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        }
        .background(BrowserBrandTheme.canvas)
        .onChange(of: editing) {
            switch editing {
            case .name(let id):
                draft.selected = id
                focus(.spaces)
            case .website: focus(.favorites)
            case nil: break
            }
        }
        .fileImporter(isPresented: $store.choosingSetupFile, allowedContentTypes: [.html, .json]) { result in
            do { store.setupSource = try result.get() }
            catch { self.error = error.localizedDescription }
        }
        .task(id: store.setupSource) {
            guard let source = store.setupSource else { return }
            error = nil
            do {
                let result = try await BrowserImport.read(source)
                try Task.checkCancellation()
                editing = nil
                draft.review(result)
            } catch {
                guard !Task.isCancelled else { return }
                self.error = error.localizedDescription
            }
            store.setupSource = nil
        }
        .task(id: retry) {
            guard draft.isWelcome else { return }
            ready = nil
            do {
                try await store.contentBlocker(for: store.activeSpace.id).setEnabled(true)?.value
                ready = true
            } catch { ready = false }
        }
    }

    private var sections: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                ForEach(draft.sections, id: \.self) { section in
                    VStack(alignment: .leading, spacing: 16) {
                        if section != .introduction { Divider() }
                        switch section {
                        case .introduction:
                            if importing { review } else { introduction }
                        case .spaces: spaceEditor
                        case .favorites:
                            if let space = draft.preview {
                                BrowserSetupPins(space: binding(for: space), editing: $editing) {
                                    focus(.favorites)
                                }.id(space.id)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                }
            }
            .scrollTargetLayout()
            .padding(6)
        }
        .scrollBounceBehavior(.basedOnSize)
        .scrollPosition($position, anchor: .center)
        .onScrollGeometryChange(for: CGFloat.self) { $0.containerSize.height } action: { old, new in
            if new < old, draft.section != .introduction, editing == nil {
                position.scrollTo(id: draft.section, anchor: .center)
            }
        }
        .onScrollPhaseChange { _, phase, context in
            guard phase == .idle, position.isPositionedByUser else { return }
            let rect = context.geometry.visibleRect
            if rect.minY <= 1 { focus(.introduction) }
            else if rect.maxY >= context.geometry.contentSize.height - 1 { focus(draft.sections.last ?? .introduction) }
            else if let section = position.viewID(type: Section.self) { focus(section) }
        }
        .onChange(of: draft.section, initial: true) {
            guard visibleSection != draft.section else { return }
            editing = nil
            let section = draft.section
            withAnimation(visibleSection == nil ? nil : motion) {
                position.scrollTo(id: section, anchor: section == .introduction ? .top : .center)
            }
            visibleSection = section
        }
    }

    private func focus(_ section: Section) {
        visibleSection = section
        if draft.section != section { draft.section = section }
    }

    private func previewTitle(for space: BrowserSpace) -> String {
        if draft.excluded.contains(space.id) { return "Excluded from import" }
        if draft.section == .favorites { return "Favorites in \(BrowserSpace.normalizedName(space.name))" }
        return "Sidebar preview"
    }

    @ViewBuilder private var preview: some View {
        if let space = draft.preview, importing || draft.section != .introduction {
            VStack(spacing: 12) {
                Text(previewTitle(for: space))
                    .font(.callout.weight(.medium)).foregroundStyle(.secondary).lineLimit(1)
                    .contentTransition(.opacity)
                BrowserSetupPreview(spaces: draft.spaces, space: space, favoritesOnly: draft.section == .favorites) { id in
                    editing = nil
                    draft.selected = id
                    if draft.excluded.contains(id) { draft.section = .introduction }
                }
            }
            .frame(maxWidth: store.sidebarRegionWidth, maxHeight: 440)
        } else {
            VStack(spacing: 16) {
                Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 84, height: 84)
                if draft.isWelcome {
                    Button(action: finish) {
                        HStack(spacing: 8) {
                            BrowserShortcutHint(text: "⌘T")
                            Text("Open a new tab").foregroundStyle(.secondary)
                        }
                    }.buttonStyle(.plain).disabled(store.setupSource != nil)
                }
            }
        }
    }

    private var introduction: some View {
        VStack(alignment: .leading, spacing: BrowserSpacing.medium) {
            VStack(alignment: .leading, spacing: 6) {
                Text(draft.isWelcome ? "Welcome to Browser" : "Import into Browser").font(.title.bold())
                if draft.isWelcome {
                    Text("Customize your sidebar or start browsing now.").foregroundStyle(.secondary)
                } else {
                    Text("Choose Arc’s StorableSidebar.json or an HTML bookmarks export to preview new Spaces.")
                        .foregroundStyle(.secondary)
                }
            }
            if store.setupSource != nil {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Reading file…")
                    Button("Stop") { store.setupSource = nil }.keyboardShortcut(.cancelAction)
                }
            } else {
                VStack(spacing: 8) {
                    if let arc = Self.arc {
                        setupAction("Import from Arc", "rectangle.split.2x1") { store.setupSource = arc }
                    }
                    setupAction("Import bookmarks", "square.and.arrow.down") { store.choosingSetupFile = true }
                }
            }
        }
    }

    private func setupAction(_ label: String, _ symbol: String, action: @escaping () -> Void) -> some View {
        Button {
            error = nil
            editing = nil
            action()
        } label: {
            HStack(spacing: 8) {
                BrowserChromeSymbolLabel(systemName: symbol).frame(width: 18)
                Text(label)
                Spacer(minLength: 0)
            }
            .padding(.horizontal, 10)
            .frame(minHeight: 32)
        }
        .buttonStyle(BrowserChromeButtonStyle(controlSize: nil))
    }

    private var spaceEditor: some View {
        VStack(alignment: .leading, spacing: SidebarGeometry.panelSpacing) {
            VStack(alignment: .leading, spacing: 4) {
                Text("Your Spaces").font(.headline).accessibilityAddTraits(.isHeader)
                Text("Each Space keeps its own tabs and sign-ins.").foregroundStyle(.secondary)
            }
            ForEach(draft.spaces.filter { !draft.imported.contains($0.id) }) { space in
                let id = space.id
                HStack {
                    BrowserSetupField(title: "Space name", text: binding(for: space).name, field: .name(id), editing: $editing)
                        .onSubmit { editing = nil }
                        .help(space.name)
                    if draft.spaces.count > 1 {
                        Button {
                            draft.spaces.removeAll { $0.id == id }
                            if draft.selected == id { draft.selected = draft.included.first?.id }
                            focus(.spaces)
                        } label: {
                            BrowserChromeSymbolLabel(systemName: "minus")
                        }
                        .buttonStyle(BrowserChromeButtonStyle())
                        .accessibilityLabel("Remove \(space.name)")
                        .help("Remove Space")
                    }
                }
            }
            let work = draft.spaces.count == 1 && draft.spaces.first?.name != "Work"
            setupAction(work ? "Add Work Space" : "Add Space", "plus") {
                let space = BrowserSpace(name: work ? "Work" : "Space \(draft.spaces.count + 1)")
                draft.spaces.append(space)
                draft.selected = space.id
                focus(.spaces)
                editing = .name(space.id)
            }
            .disabled(draft.included.count >= BrowserSession.maximumSpaceCount)
        }
    }

    private var review: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(draft.isBookmarks ? "Import bookmarks" : "Import from Arc").font(.title.bold())
            if draft.isBookmarks {
                Text("Your bookmarks and folders will appear in Saved in a new Space.").foregroundStyle(.secondary)
            } else {
                Text("The first \(BrowserSpace.maximumPinnedTabCount) favorites become pins. Other favorites and pinned tabs go to Saved. You’ll sign in again.")
                    .foregroundStyle(.secondary)
            }
            if draft.spaces.count > draft.imported.count {
                Text("These will be added alongside the Spaces you set up.").foregroundStyle(.secondary)
            }
            ForEach(draft.spaces.filter { draft.imported.contains($0.id) }) { space in
                HStack {
                    if draft.imported.count > 1 {
                        Toggle("Include \(space.name)", isOn: Binding(
                            get: { !draft.excluded.contains(space.id) },
                            set: { draft.include(space.id, $0) })).labelsHidden()
                    }
                    Button {
                        editing = nil
                        draft.selected = space.id
                        focus(.introduction)
                    } label: {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(space.name).lineLimit(1).fontWeight(draft.preview?.id == space.id ? .semibold : .regular)
                            Text("^[\(space.tabs.count) tab](inflect: true) · ^[\(space.folders.count) folder](inflect: true)")
                                .font(.callout).foregroundStyle(.secondary)
                        }.frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
                .padding(7)
                .browserHoverSurface(isSelected: draft.preview?.id == space.id)
            }
            if draft.skipped > 0 { Text("Skipped ^[\(draft.skipped) unsupported link](inflect: true).").foregroundStyle(.secondary) }
            setupAction("Remove import", "minus") { draft.removeImport() }
                .keyboardShortcut(.cancelAction)
        }
    }

    private var protection: some View {
        HStack {
            Image(systemName: draft.blocking ? "checkmark.shield" : "shield").font(.title3)
            VStack(alignment: .leading, spacing: 3) {
                Text("Block ads and trackers").fontWeight(.medium)
                if draft.blocking {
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
            Toggle("Block ads and trackers", isOn: $draft.blocking).labelsHidden().toggleStyle(.switch)
        }.padding(.horizontal, 6)
    }

    private func binding(for space: BrowserSpace) -> Binding<BrowserSpace> {
        Binding {
            draft.spaces.first { $0.id == space.id } ?? space
        } set: { updated in
            if let index = draft.spaces.firstIndex(where: { $0.id == space.id }) {
                draft.spaces[index] = updated
            }
        }
    }

    private func finish() {
        do { try store.finishSetup() }
        catch { self.error = error.localizedDescription }
    }
}
