import Foundation

extension BrowserImport {
    private typealias Object = [String: Any]

    private static func pairs(_ value: Any?) -> [(Any, Any)] {
        guard let array = value as? [Any] else { return [] }
        return stride(from: 1, to: array.count, by: 2).map { (array[$0 - 1], array[$0]) }
    }

    private static func profile(_ value: Any?) -> String {
        let custom = (value as? Object)?["custom"] as? Object
        return (custom?["_0"] as? Object)?["directoryBasename"] as? String ?? "Default"
    }

    mutating func arc(_ data: Data) throws {
        guard let json = try? JSONSerialization.jsonObject(with: data) as? Object,
            let sidebar = json["sidebar"] as? Object, let containers = sidebar["containers"] as? [Any]
        else { throw Failure.invalid }
        let groups = Self.pairs(containers).compactMap { key, value -> Object? in
            guard (key as? Object)?["littleBrowser"] == nil else { return nil }
            return value as? Object
        }
        let main = groups.first { $0["spaces"] != nil }
        guard let main, let entries = main["items"] as? [Any], let sources = main["spaces"] as? [Any] else {
            throw Failure.invalid
        }
        var items: [String: Object] = [:]
        var children: [String: [String]] = [:]
        for case let item as Object in entries {
            guard let id = item["id"] as? String else { continue }
            items[id] = item
            if let parent = item["parentID"] as? String { children[parent, default: []].append(id) }
        }
        let favorites = Self.pairs(main["topAppsContainerIDs"])
        for case let source as Object in sources where source["id"] != nil {
            guard spaces.count < BrowserSession.maximumSpaceCount else { throw Failure.tooLarge }
            var space = BrowserSpace(sidebarOrderIDs: [])
            let name = source["title"] as? String ?? ""
            space.name = name.isEmpty ? "Space \(spaces.count + 1)" : BrowserSpace.normalizedName(name)
            let profile = Self.profile(source["profile"])
            let roots = Self.pairs(source["newContainerIDs"]) + Self.pairs(source["containerIDs"])
            var seen = Set<String>()
            func visit(_ id: String, _ placement: BrowserTab.Placement, parent: UUID? = nil, depth: Int = 0) throws {
                try Task.checkCancellation()
                guard seen.insert(id).inserted else { return }
                guard depth <= 40 else { throw Failure.tooLarge }
                let item = items[id]
                let fields = item?["data"] as? Object
                let title = item?["title"] as? String
                if let tab = fields?["tab"] as? Object {
                    try add(tab["savedURL"] as? String ?? "", title: tab["savedTitle"] as? String, custom: title,
                            to: &space, placement: placement, parent: parent)
                    return
                }
                var folderID = parent
                if fields?["list"] != nil, depth > 0, placement != .pinned {
                    folderID = try folder(title ?? "", in: &space, parent: parent, placement: placement)
                }
                let start = space.tabs.count
                let splitCount = space.splits.count
                let listed = item?["childrenIds"] as? [String] ?? []
                for child in listed + (placement == .saved ? children[id] ?? [] : []) {
                    try visit(child, placement, parent: folderID, depth: depth + 1)
                }
                if fields?["splitView"] != nil, space.splits.count == splitCount,
                    (2...BrowserSplit.maximumTabCount).contains(space.tabs.count - start)
                {
                    space.splits.append(BrowserSplit(tabIDs: space.tabs[start...].map(\.id)))
                }
            }
            for (descriptor, value) in favorites where Self.profile(descriptor) == profile {
                if let root = value as? String { try visit(root, .pinned) }
            }
            for (label, value) in roots {
                let kind = label as? String ?? (label as? Object)?.keys.first
                guard let root = value as? String, kind == "pinned" || kind == "unpinned" else { continue }
                try visit(root, kind == "pinned" ? .saved : .current)
            }
            space.limitPinnedTabs()
            spaces.append(space)
        }
    }
}
