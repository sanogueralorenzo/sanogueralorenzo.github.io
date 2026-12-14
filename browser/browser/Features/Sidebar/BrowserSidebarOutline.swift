import Foundation

struct BrowserSidebarEntry: Identifiable {
    enum Kind {
        case folder(BrowserFolder)
        case tab(BrowserTab)
    }
    let id: UUID
    let kind: Kind
}

struct BrowserSidebarOutline {
    private struct Section: Hashable {
        let parent: UUID?
        let placement: BrowserTab.Placement
    }

    private let space: BrowserSpace
    private let tabIndices: [UUID: Int]
    let order: [UUID]
    private(set) var pins: [BrowserTab] = []
    private var sections: [Section: [BrowserSidebarEntry]] = [:]

    init(_ space: BrowserSpace) {
        self.space = space
        order = space.orderedSidebarIDs
        tabIndices = Dictionary(uniqueKeysWithValues: space.tabs.indices.map { (space.tabs[$0].id, $0) })
        let folders = Dictionary(uniqueKeysWithValues: space.folders.indices.map { (space.folders[$0].id, $0) })
        for id in order {
            if let tab = tab(id) {
                if tab.placement == .pinned {
                    pins.append(tab)
                    continue
                }
                let key = Section(parent: tab.folderID, placement: tab.placement)
                sections[key, default: []].append(.init(id: id, kind: .tab(tab)))
            } else if let index = folders[id] {
                let folder = space.folders[index]
                guard folder.kind == .regular else { continue }
                let key = Section(parent: folder.parentID, placement: folder.placement ?? .saved)
                sections[key, default: []].append(.init(id: id, kind: .folder(folder)))
            }
        }
    }

    func tab(_ id: UUID) -> BrowserTab? { tabIndices[id].map { space.tabs[$0] } }

    func entries(parentID: UUID?, placement: BrowserTab.Placement, keeping: UUID? = nil) -> [BrowserSidebarEntry] {
        let entries = sections[Section(parent: parentID, placement: placement)] ?? []
        guard let keeping else { return entries }
        let path = space.folderPath(to: keeping)
        let kept = space.splits.first { $0.tabIDs.contains(keeping) }?.tabIDs ?? [keeping]
        return entries.filter { path.contains($0.id) || kept.contains($0.id) }
    }

    func itemIDs(collapsed: ((UUID) -> UUID?)? = nil) -> [UUID] {
        var result = pins.map(\.id)
        func append(_ folder: BrowserFolder, keeping: UUID? = nil) {
            result.append(folder.id)
            let kept = keeping ?? (!folder.isExpanded ? collapsed?(folder.id) : nil)
            if collapsed == nil || folder.isExpanded || kept != nil {
                walk(folder.id, folder.placement ?? .saved, kept)
            }
        }
        func walk(_ parent: UUID?, _ placement: BrowserTab.Placement, _ keeping: UUID? = nil) {
            for entry in entries(parentID: parent, placement: placement, keeping: keeping) {
                switch entry.kind {
                case .folder(let folder): append(folder, keeping: keeping)
                case .tab: result.append(entry.id)
                }
            }
        }
        for folder in space.liveFolders { append(folder) }
        walk(nil, .saved)
        walk(nil, .current)
        return result
    }
}

extension BrowserSpace {
    func folderTree(_ roots: some Sequence<UUID>) -> Set<UUID> {
        var covered = Set(roots)
        guard !covered.isEmpty else { return [] }
        var children: [UUID: [UUID]] = [:]
        for folder in folders {
            if let parent = folder.parentID { children[parent, default: []].append(folder.id) }
        }
        var pending = Array(covered)
        while let parent = pending.popLast() {
            for child in children[parent] ?? [] where covered.insert(child).inserted { pending.append(child) }
        }
        return covered
    }

    var pinnedTabs: [BrowserTab] {
        let pins = Dictionary(uniqueKeysWithValues: tabs.filter { $0.placement == .pinned }.map { ($0.id, $0) })
        return pins.isEmpty ? [] : orderedSidebarIDs.compactMap { pins[$0] }
    }

    var liveFolders: [BrowserFolder] { isPrivate ? [] : folders.filter { $0.kind == .github } }
    var sidebarItemIDs: [UUID] { BrowserSidebarOutline(self).itemIDs() }

    var splitGroups: [UUID: [UUID]] {
        Dictionary(uniqueKeysWithValues: splits.flatMap { split in split.tabIDs.map { ($0, split.tabIDs) } })
    }

    var orderedSidebarIDs: [UUID] {
        let all = folders.map(\.id) + tabs.map(\.id)
        if sidebarOrderIDs == nil && splits.isEmpty { return all }
        let available = Set(all)
        var seen = Set<UUID>()
        let order = ((sidebarOrderIDs ?? []) + all).filter { available.contains($0) && seen.insert($0).inserted }
        if splits.isEmpty { return order }
        let groups = splitGroups
        return order.flatMap { id in
            guard let group = groups[id] else { return [id] }
            return group.first == id ? group : []
        }
    }
    func folderPath(to tabID: UUID) -> Set<UUID> {
        let byID = Dictionary(uniqueKeysWithValues: folders.map { ($0.id, $0) })
        var path = Set<UUID>()
        var parent = tabs.first { $0.id == tabID }?.folderID
        while let id = parent, path.insert(id).inserted { parent = byID[id]?.parentID }
        return path
    }

    mutating func reorderSidebarItems(_ ids: [UUID], before: UUID?) {
        guard !ids.contains(before ?? UUID()) else { return }
        let all = orderedSidebarIDs
        let available = Set(all)
        var seen = Set<UUID>()
        let moving = ids.filter { available.contains($0) && seen.insert($0).inserted }
        var remaining = all.filter { !seen.contains($0) }
        let destination = before.flatMap { remaining.firstIndex(of: $0) } ?? remaining.count
        remaining.insert(contentsOf: moving, at: destination)
        sidebarOrderIDs = remaining
    }
}

extension BrowserStore {
    func reorderSidebarItems(_ ids: [UUID], in spaceID: UUID, before: UUID?) {
        guard let index = session.spaces.firstIndex(where: { $0.id == spaceID }) else { return }
        session.spaces[index].reorderSidebarItems(ids, before: before)
    }
}
