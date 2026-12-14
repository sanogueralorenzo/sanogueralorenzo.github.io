import Foundation

struct BrowserImport {
    enum Failure: LocalizedError {
        case invalid, tooLarge, empty

        var errorDescription: String? {
            switch self {
            case .invalid: "Choose Arc’s StorableSidebar.json or an HTML bookmarks export."
            case .tooLarge: "This file is too large or too deeply nested. Try a smaller export."
            case .empty: "No Spaces or web bookmarks were found."
            }
        }
    }

    var spaces: [BrowserSpace] = []
    var skipped = 0
    var hasFavorites = false
    var isBookmarks = false

    @concurrent static func read(_ url: URL) async throws -> BrowserImport {
        let limit = 64 * 1_024 * 1_024
        let info = try url.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey])
        guard info.isRegularFile == true, info.isSymbolicLink != true else { throw Failure.invalid }
        guard let size = info.fileSize, size <= limit else { throw Failure.tooLarge }
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        guard let data = try file.read(upToCount: limit + 1), data.count <= limit else { throw Failure.invalid }
        try Task.checkCancellation()
        var result = BrowserImport()
        if url.pathExtension.lowercased() == "json" {
            try result.arc(data)
        } else {
            result.isBookmarks = true
            try result.bookmarks(data)
        }
        guard !result.spaces.isEmpty else { throw Failure.empty }
        result.hasFavorites = result.spaces.contains { space in space.tabs.contains { $0.placement == .pinned } }
        return result
    }

    static func webURL(_ text: String) -> URL? {
        guard let url = URL(string: text.trimmingCharacters(in: .whitespacesAndNewlines)),
            ["http", "https"].contains(url.scheme?.lowercased() ?? ""), url.host?.isEmpty == false,
            url.user == nil, url.password == nil
        else { return nil }
        return url
    }

    mutating func add(_ address: String, title: String?, custom: String? = nil, to space: inout BrowserSpace,
                      placement: BrowserTab.Placement, parent: UUID?) throws {
        try Task.checkCancellation()
        guard let url = Self.webURL(address) else { skipped += 1; return }
        guard space.tabs.count < BrowserSpace.maximumTabCount else { throw Failure.tooLarge }
        let name = title.flatMap { $0.isEmpty ? nil : $0 } ?? url.host ?? address
        let tab = BrowserTab(
            title: BrowserTab.limitedTitle(name), url: url, savedURL: placement == .current ? nil : url,
            placement: placement, folderID: parent,
            customTitle: custom.flatMap { $0.isEmpty ? nil : BrowserTab.limitedTitle($0) })
        space.tabs.append(tab)
        space.sidebarOrderIDs?.append(tab.id)
    }

    func folder(_ title: String, in space: inout BrowserSpace, parent: UUID?, placement: BrowserTab.Placement) throws -> UUID {
        guard space.folders.count < 4096 else { throw Failure.tooLarge }
        var folder = BrowserFolder()
        folder.title = BrowserTab.limitedTitle(title.isEmpty ? "Folder" : title)
        folder.parentID = parent
        folder.placement = placement
        space.folders.append(folder)
        space.sidebarOrderIDs?.append(folder.id)
        return folder.id
    }

    private mutating func bookmarks(_ data: Data) throws {
        guard let document = try? XMLDocument(data: data, options: [.documentTidyHTML, .nodeLoadExternalEntitiesNever]),
            let root = document.rootElement() else { throw Failure.invalid }
        var space = BrowserSpace(name: "Bookmarks", sidebarOrderIDs: [])
        var heading: String?
        func walk(_ element: XMLElement, parent: UUID?, depth: Int) throws {
            guard depth <= 32 else { throw Failure.tooLarge }
            for case let child as XMLElement in element.children ?? [] {
                switch child.name?.lowercased() {
                case "h3":
                    heading = child.stringValue?.trimmingCharacters(in: .whitespacesAndNewlines)
                case "dl":
                    var id = parent
                    if let title = heading {
                        id = try folder(title, in: &space, parent: parent, placement: .saved)
                        heading = nil
                    }
                    try walk(child, parent: id, depth: depth + (id == parent ? 0 : 1))
                case "a":
                    if let href = child.attribute(forName: "href")?.stringValue {
                        try add(href, title: child.stringValue?.trimmingCharacters(in: .whitespacesAndNewlines),
                                to: &space, placement: .saved, parent: parent)
                    }
                default:
                    try walk(child, parent: parent, depth: depth)
                }
            }
        }
        try walk(root, parent: nil, depth: 0)
        guard !space.tabs.isEmpty else { throw Failure.empty }
        spaces = [space]
    }
}

extension BrowserStore {
    func finishSetup(importing imported: [BrowserSpace]? = nil, selection: UUID? = nil) throws {
        let setup = welcome
        var additions = imported ?? []
        if let setup, imported == nil || setup.customized { additions.insert(contentsOf: setup.spaces, at: 0) }
        guard !isClosed, !activeSpace.isPrivate, !additions.isEmpty else { throw BrowserImport.Failure.empty }
        let target = imported.flatMap { items in items.first { $0.id == selection } ?? items.first }?.id ?? setup?.selected
        let index = additions.firstIndex { $0.id == target } ?? 0
        var next = session
        if setup != nil, next.spaces.count == 1, activeSpace == BrowserSpace(id: activeSpace.id) {
            additions[index].id = activeSpace.id
            next.spaces.removeAll()
        }
        guard next.spaces.count + additions.count <= BrowserSession.maximumSpaceCount else {
            throw BrowserSpaceFailure.limit
        }
        var names = Set(next.spaces.map(\.name))
        for index in additions.indices {
            let base = BrowserSpace.normalizedName(additions[index].name)
            var name = base
            var suffix = 2
            while !names.insert(name).inserted {
                name = "\(base) \(suffix)"
                suffix += 1
            }
            additions[index].name = name
        }
        next.spaces += additions
        if let setup { next.preferences.blocksContent = setup.blocking }
        try next.validate()
        session = next
        if setup?.blocking == false {
            owner.contentBlockers[activeSpace.id]?.setEnabled(false)
            reloadContentBlocking()
        }
        importPresented = false
        selectSpace(additions[index].id)
        if setup != nil {
            showsFirstShortcuts = true
            presentAddress(target: .newTab)
        }
        changed()
    }
}
