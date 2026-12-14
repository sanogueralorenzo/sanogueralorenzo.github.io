import SwiftUI

struct BrowserSetupView: View {
    let store: BrowserStore
    var importOnly = false
    @State private var draft = [BrowserSpace()]
    @State private var imported: BrowserImport?
    @State private var excluded = Set<UUID>()
    @State private var selected: UUID?
    @State private var choosingPins = false
    @State private var blocking = true
    @State private var ready: Bool?
    @State private var retry = 0
    @State private var choosingFile = false
    @State private var source: URL?
    @State private var error: String?
    @FocusState private var editing: UUID?

    private var spaces: [BrowserSpace] { imported?.spaces ?? draft }
    private var included: [BrowserSpace] { spaces.filter { !excluded.contains($0.id) } }
    private var preview: BrowserSpace { spaces.first { $0.id == selected } ?? spaces[0] }
    private static let arc: URL? = {
        guard ProcessInfo.processInfo.environment["BROWSER_REVIEW_DATA_DIRECTORY"] == nil,
            let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
        else { return nil }
        let url = base.appendingPathComponent("Arc/StorableSidebar.json")
        return FileManager.default.isReadableFile(atPath: url.path) ? url : nil
    }()

    var body: some View {
        HStack(spacing: 0) {
            if !importOnly || imported != nil {
                BrowserSetupSidebar(spaces: choosingPins ? included : spaces, selection: $selected, space: preview)
                    .frame(width: 224).padding(8)
            }
            GeometryReader { geometry in
                ScrollView {
                    VStack(alignment: .leading, spacing: 20) {
                        if choosingPins {
                            BrowserSetupPins(space: Binding(
                                get: { preview },
                                set: { space in
                                    guard let i = spaces.firstIndex(where: { $0.id == space.id }) else { return }
                                    if imported != nil { imported?.spaces[i] = space } else { draft[i] = space }
                                }))
                        } else if let imported {
                            review(imported)
                        } else {
                            introduction
                        }
                        if !importOnly && !choosingPins { protection }
                        if let error { Text(error).foregroundStyle(.red).fixedSize(horizontal: false, vertical: true) }
                        actions
                    }
                    .frame(maxWidth: 402)
                    .padding(.horizontal, 28).padding(.vertical, importOnly ? 24 : 44)
                    .frame(maxWidth: .infinity, minHeight: geometry.size.height)
                }
            }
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
            } catch {
                guard !Task.isCancelled else { return }
                self.error = error.localizedDescription
            }
            self.source = nil
        }
        .task(id: retry) {
            guard !importOnly else { return }
            ready = nil
            do {
                try await store.contentBlocker(for: store.activeSpace.id).setEnabled(true)?.value
                ready = true
            } catch { ready = false }
        }
    }

    private var introduction: some View {
        VStack(alignment: .leading, spacing: 16) {
            Image(nsImage: NSApp.applicationIconImage).resizable().frame(width: 68, height: 68).padding(.leading, -6)
            Text(importOnly ? "Import into Browser" : "Welcome to Browser").font(.largeTitle.bold())
            if importOnly {
                Text("Choose Arc’s StorableSidebar.json or an HTML bookmarks export. You’ll preview it before adding new Spaces.")
                    .foregroundStyle(.secondary)
            } else {
                Text("Each Space keeps its own tabs and sign-ins. Start with Personal, or add another for work.")
                    .foregroundStyle(.secondary)
                ForEach($draft) { $space in
                    let id = space.id
                    HStack {
                        TextField("Space name", text: $space.name)
                            .focused($editing, equals: id).controlSize(.large)
                        if draft.count > 1 {
                            Button("Remove Space", systemImage: "minus.circle") {
                                draft.removeAll { $0.id == id }
                            }.labelStyle(.iconOnly).buttonStyle(.plain)
                        }
                    }
                }
                HStack(spacing: 16) {
                    let work = draft.count == 1 && draft[0].name != "Work"
                    Button(work ? "Add Work Space" : "Add Space", systemImage: "plus") {
                        let space = BrowserSpace(name: work ? "Work" : "")
                        draft.append(space)
                        editing = space.id
                    }.disabled(draft.count >= BrowserSession.maximumSpaceCount)
                    Button("Choose favorites…", systemImage: "pin") { choosingPins = true }
                }.buttonStyle(.link)
            }
            Divider()
            if source != nil {
                HStack {
                    ProgressView().controlSize(.small)
                    Text("Reading sidebar…")
                    Button("Cancel") { source = nil }
                }
            } else {
                HStack {
                    if let arc = Self.arc {
                        Button("Import from Arc…") { source = arc }
                    }
                    Button(Self.arc == nil ? "Import bookmarks or Arc sidebar…" : "Choose a file…") {
                        choosingFile = true
                    }
                }
            }
        }
    }

    private func review(_ result: BrowserImport) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("Choose Spaces to import").font(.title.bold())
            Text(result.hasFavorites
                ? "The first eight favorites become pins. Other favorites and pinned tabs go to Saved. You’ll sign in again."
                : "Bookmarks and Arc’s pinned tabs go to Saved. History, passwords and sign-ins stay behind.")
                .foregroundStyle(.secondary)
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
                        HStack {
                            Text(space.name).lineLimit(1).fontWeight(preview.id == space.id ? .semibold : .regular)
                            Spacer()
                            Text("^[\(space.tabs.count) tab](inflect: true) · ^[\(space.folders.count) folder](inflect: true)")
                                .foregroundStyle(.secondary).fixedSize()
                        }.contentShape(Rectangle())
                    }.buttonStyle(.plain)
                }
            }
            if result.skipped > 0 { Text("Skipped \(result.skipped) unsupported links.").foregroundStyle(.secondary) }
            if !importOnly && !included.isEmpty && !result.hasFavorites {
                Button("Choose favorites…", systemImage: "pin") {
                    selected = included.first?.id
                    choosingPins = true
                }.buttonStyle(.link)
            }
        }
    }

    private var protection: some View {
        HStack {
            Image(systemName: "checkmark.shield").font(.title2)
            VStack(alignment: .leading, spacing: 3) {
                Text("Block ads and trackers").fontWeight(.medium)
                if blocking {
                    if ready == false {
                        HStack {
                            Text("Couldn’t load filters.")
                            Button("Retry") { retry += 1 }.buttonStyle(.link)
                        }.font(.callout)
                    } else {
                        Text(ready == true ? "Filters ready" : "Preparing filters…").foregroundStyle(.secondary).font(.callout)
                    }
                }
            }
            Spacer()
            Toggle("Block ads and trackers", isOn: $blocking).labelsHidden().toggleStyle(.switch)
        }
    }

    private var actions: some View {
        HStack {
            if choosingPins || imported != nil || importOnly {
                Button(importOnly && imported == nil ? "Cancel" : "Back") {
                    error = nil
                    if choosingPins { choosingPins = false }
                    else if imported != nil {
                        imported = nil
                        selected = nil
                        excluded.removeAll()
                    } else { store.importPresented = false }
                }.keyboardShortcut(.cancelAction)
            }
            if !importOnly || imported != nil {
                Button {
                    do { try store.finishSetup(included, blocking: importOnly ? nil : blocking) }
                    catch { self.error = error.localizedDescription }
                } label: {
                    Text(imported == nil ? "Start browsing" : "Import selected")
                        .fontWeight(.medium).frame(maxWidth: .infinity)
                }
                .buttonStyle(.borderedProminent).keyboardShortcut(.defaultAction)
                .disabled(included.isEmpty || source != nil)
            }
        }.controlSize(.large)
    }
}
