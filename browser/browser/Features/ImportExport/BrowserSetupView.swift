import SwiftUI

@MainActor @Observable
final class BrowserWelcome {
    var spaces = [BrowserSpace()]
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
    @State private var selected: UUID?
    @State private var ready: Bool?
    @State private var retry = 0
    @State private var choosingFile = false
    @State private var source: URL?
    @State private var error: String?
    @FocusState private var editing: UUID?

    private var spaces: [BrowserSpace] { imported?.spaces ?? welcome?.spaces ?? [] }
    private var included: [BrowserSpace] { spaces.filter { !excluded.contains($0.id) } }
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
                ScrollView {
                    VStack(alignment: .leading, spacing: 16) {
                        if !path.isEmpty {
                            Button("Back", systemImage: "chevron.left", action: back)
                                .buttonStyle(.plain).foregroundStyle(.secondary).keyboardShortcut(.cancelAction)
                        }
                        switch path.last {
                        case .spaces:
                            if let welcome { spaceEditor(welcome) }
                        case .favorites:
                            if let preview {
                                BrowserSetupPins(space: Binding(get: { self.preview ?? preview }, set: { updateSpace($0) }))
                                    .id(preview.id)
                            }
                        case .review:
                            if let imported { review(imported) }
                        case nil:
                            introduction
                        }
                        if let error { Text(error).foregroundStyle(.red).fixedSize(horizontal: false, vertical: true) }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(4)
                }
                .id(path.last)
                if let welcome { protection(welcome) }
                if welcome != nil || imported != nil {
                    Button(action: finish) {
                        Text(imported == nil ? "Start browsing" : "Import selected")
                            .fontWeight(.medium).frame(maxWidth: .infinity)
                    }
                    .buttonStyle(.borderedProminent).controlSize(.large).keyboardShortcut(.defaultAction)
                    .disabled(included.isEmpty || source != nil)
                } else {
                    Button("Cancel") { store.importPresented = false }.keyboardShortcut(.cancelAction)
                }
            }
            .padding(.horizontal, SidebarGeometry.contentInset)
            .padding(.bottom, 14)
            .padding(.top, welcome == nil ? 16 : SidebarGeometry.titlebarHeight + 8)
            .frame(width: store.sidebarWidth)
            .modifier(BrowserSidebarPanel())

            Group {
                if !path.isEmpty, let preview {
                    BrowserSetupPreview(
                        spaces: path.last == .favorites ? included : spaces, selection: $selected, space: preview
                    )
                    .frame(maxWidth: store.sidebarWidth, maxHeight: 400)
                } else {
                    VStack(spacing: 16) {
                        Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 84, height: 84)
                        if welcome != nil {
                            Button("⌘T   Open a new tab", action: finish)
                                .buttonStyle(.plain).foregroundStyle(.secondary).disabled(source != nil)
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
                let result = try await Task.detached(priority: .userInitiated) { try BrowserImport.read(source) }.value
                guard !Task.isCancelled else { return }
                selected = result.spaces.first?.id
                imported = result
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
                            Text("^[\(welcome.spaces.count) Space](inflect: true) · ^[\(welcome.spaces.flatMap(\.tabs).count) favorite](inflect: true)")
                        } else {
                            Text("Start with Personal, or bring your sidebar with you.")
                        }
                    } else {
                        Text("Choose Arc’s StorableSidebar.json or an HTML bookmarks export to preview new Spaces.")
                    }
                }.foregroundStyle(.secondary)
            }
            if source != nil {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Reading sidebar…")
                    Button("Cancel") { source = nil }
                }
            } else {
                VStack(spacing: 3) {
                    if let arc = Self.arc {
                        row("Import from Arc", "rectangle.split.2x1") { source = arc }
                    }
                    row(Self.arc == nil ? "Import bookmarks or Arc…" : "Import bookmarks…", "square.and.arrow.down") {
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
                    TextField("Space name", text: $space.name).focused($editing, equals: id).controlSize(.large)
                    if welcome.spaces.count > 1 {
                        Button("Remove Space", systemImage: "minus.circle") {
                            welcome.spaces.removeAll { $0.id == id }
                        }.labelStyle(.iconOnly).buttonStyle(.plain)
                    }
                }
            }
            let work = welcome.spaces.count == 1 && welcome.spaces[0].name != "Work"
            Button(work ? "Add Work Space" : "Add Space", systemImage: "plus") {
                let space = BrowserSpace(name: work ? "Work" : "")
                welcome.spaces.append(space)
                editing = space.id
            }.disabled(welcome.spaces.count >= BrowserSession.maximumSpaceCount)
            row("Choose favorites", "pin") { path.append(.favorites) }
        }
    }

    private func review(_ result: BrowserImport) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Choose Spaces").font(.title.bold())
            Text(result.hasFavorites
                ? "The first eight favorites become pins. Other favorites and pinned tabs go to Saved. You’ll sign in again."
                : "Bookmarks and Arc’s pinned tabs go to Saved. History, passwords and sign-ins stay behind.")
                .foregroundStyle(.secondary)
            if store.welcome?.customized == true {
                Text("These will be added alongside the Spaces you set up.").foregroundStyle(.secondary)
            }
            ForEach(result.spaces) { space in
                HStack {
                    Toggle("Include \(space.name)", isOn: Binding(
                        get: { !excluded.contains(space.id) },
                        set: { include in
                            if include { excluded.remove(space.id) } else { excluded.insert(space.id) }
                            selected = space.id
                        })).labelsHidden()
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
            }
            if result.skipped > 0 { Text("Skipped \(result.skipped) unsupported links.").foregroundStyle(.secondary) }
            if welcome != nil && !included.isEmpty && !result.hasFavorites {
                row("Choose favorites", "pin") {
                    selected = included.first?.id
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
            selected = nil
            excluded.removeAll()
        }
    }

    private func finish() {
        do { try store.finishSetup(importing: imported == nil ? nil : included) }
        catch { self.error = error.localizedDescription }
    }
}
