import Foundation

struct BrowserSetupDraft: Codable {
    enum Section: String, Codable, CaseIterable {
        case introduction, spaces, favorites
    }

    let isWelcome: Bool
    var spaces: [BrowserSpace]
    var selected: UUID?
    var blocking = true
    var section = Section.introduction
    var imported = Set<UUID>()
    var excluded = Set<UUID>()
    var isBookmarks = false
    var skipped = 0

    init(isWelcome: Bool) {
        self.isWelcome = isWelcome
        spaces = isWelcome ? [BrowserSpace()] : []
    }

    var preview: BrowserSpace? { spaces.first { $0.id == selected } ?? spaces.first }
    var included: [BrowserSpace] { spaces.filter { !excluded.contains($0.id) } }
    var importCount: Int { imported.subtracting(excluded).count }
    var canFinish: Bool { !included.isEmpty && (imported.isEmpty || importCount > 0) }
    var sections: [Section] {
        guard isWelcome else { return [.introduction] }
        if let preview, excluded.contains(preview.id) { return [.introduction, .spaces] }
        return Section.allCases
    }

    mutating func review(_ result: BrowserImport) {
        if spaces.count == 1, let first = spaces.first, first == BrowserSpace(id: first.id) {
            spaces.removeAll()
        }
        imported = Set(result.spaces.map(\.id))
        spaces.append(contentsOf: result.spaces)
        selected = result.spaces.first?.id
        isBookmarks = result.isBookmarks
        skipped = result.skipped
        section = .introduction
    }

    mutating func removeImport() {
        spaces.removeAll { imported.contains($0.id) }
        imported.removeAll()
        excluded.removeAll()
        if isWelcome && spaces.isEmpty { spaces.append(BrowserSpace()) }
        selected = spaces.first?.id
        section = .introduction
    }

    mutating func include(_ id: UUID, _ include: Bool) {
        if include {
            excluded.remove(id)
            selected = id
        } else {
            excluded.insert(id)
            if selected == id { selected = included.first?.id ?? id }
        }
        section = .introduction
    }

    mutating func movePage(forward: Bool) {
        let pages = sections
        guard let index = pages.firstIndex(of: section) else { return }
        let next = index + (forward ? 1 : -1)
        if pages.indices.contains(next) { section = pages[next] }
    }
}

extension BrowserStore {
    func finishSetup() throws {
        guard let draft = setup, setupSource == nil, draft.canFinish else { return }
        guard !isClosed, !activeSpace.isPrivate else { throw BrowserImport.Failure.empty }
        var additions = draft.included
        let index = additions.firstIndex { $0.id == draft.selected } ?? 0
        var next = session
        if draft.isWelcome, next.spaces.count == 1, activeSpace == BrowserSpace(id: activeSpace.id) {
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
        if draft.isWelcome { next.preferences.blocksContent = draft.blocking }
        try next.validate()
        session = next
        setup = nil
        if draft.isWelcome && !draft.blocking {
            owner.contentBlockers[activeSpace.id]?.setEnabled(false)
            reloadContentBlocking()
        }
        selectSpace(additions[index].id)
        if draft.isWelcome {
            showsFirstShortcuts = true
            presentAddress(target: .newTab)
        }
        changed()
    }
}
