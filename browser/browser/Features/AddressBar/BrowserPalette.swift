import AppKit
import Foundation

@MainActor enum BrowserPaletteAction {
    case address(URL), splitTab(UUID), perform((BrowserStore) -> Void)
}

@MainActor struct BrowserPaletteResult: Identifiable {
    let id: String
    let title: String
    let subtitle: String
    let symbol: String
    var address: URL? = nil
    var isWebSearch = false
    let score: Double
    let action: BrowserPaletteAction
}

@MainActor final class BrowserPaletteSearch {
    private var pages: [UUID: BrowserAddressMatch] = [:]
    private var history: (query: String, spaceID: UUID, revision: UInt64, visits: [BrowserVisit])?
    private var previous: (input: String, revision: UInt64, results: [BrowserPaletteResult])?

    func results(_ input: String, in store: BrowserStore) -> [BrowserPaletteResult] {
        let revision = store.session.revision
        if let previous, previous.input == input, previous.revision == revision { return previous.results }
        let results = store.paletteResults(input, search: self)
        previous = (input, revision, results)
        return results
    }

    func searchHistory(_ query: String, in session: BrowserSession, spaceID: UUID, offer: (BrowserVisit, Double) -> Void) {
        var visits = session.history
        if let history, history.spaceID == spaceID, history.revision == session.revision, query.hasPrefix(history.query) {
            visits = history.visits
        }
        var matches: [BrowserVisit] = []
        for visit in visits where visit.spaceID == spaceID {
            guard let score = score(query, id: visit.id, title: visit.title, address: visit.url) else { continue }
            if !query.isEmpty { matches.append(visit) }
            offer(visit, score)
        }
        history = query.isEmpty ? nil : (query, spaceID, session.revision, matches)
    }

    func score(_ query: String, id: UUID, title: String, address: URL?) -> Double? {
        guard !query.isEmpty else { return 0 }
        if let page = pages[id], page.title == title, page.address == address { return page.score(query) }
        let page = BrowserAddressMatch(title: title, address: address)
        pages[id] = page
        return page.score(query)
    }
}

extension BrowserStore {
    fileprivate func paletteResults(_ input: String, search: BrowserPaletteSearch) -> [BrowserPaletteResult] {
        let activeSpace = self.activeSpace
        let source = addressTarget?.splitSource
        let commandOnly = source == nil && input.hasPrefix(">")
        let query = (commandOnly ? String(input.dropFirst()) : input).trimmingCharacters(in: .whitespacesAndNewlines)
        let match = BrowserAddressMatch.folded(query)
        let explicit = commandOnly ? nil : SearchProvider.explicitAddress(query)
        var results: [BrowserPaletteResult] = []
        func ranksHigher(_ a: BrowserPaletteResult, _ b: BrowserPaletteResult) -> Bool {
            a.score == b.score ? a.title < b.title : a.score > b.score
        }
        func offer(_ result: BrowserPaletteResult) {
            if explicit != nil {
                results.append(result)
                return
            }
            let index = results.firstIndex { ranksHigher(result, $0) } ?? results.count
            guard index < 10 else { return }
            results.insert(result, at: index)
            if results.count > 10 { results.removeLast() }
        }
        let visibleSpaces = source == nil
            ? session.spaces.filter { $0.isPrivate == activeSpace.isPrivate } : [activeSpace]
        let splitTargets = source.map { splitCandidates(beside: $0) }
        if !commandOnly {
            for space in visibleSpaces {
                for tab in space.tabs where !tab.isSettings && (splitTargets?.contains(tab.id) ?? true) {
                    let title = tab.customTitle ?? tab.title
                    if let score = search.score(match, id: tab.id, title: title, address: tab.url) {
                        let bonus = tab.placement == .current ? 20.0 : 35.0
                        offer(
                            .init(
                                id: "tab-\(tab.id)", title: title,
                                subtitle: source == nil ? "\(space.name) · Switch to Tab" : "Add to Split View",
                                symbol: "rectangle.on.rectangle", address: tab.url,
                                score: score + bonus + (space.id == activeSpace.id ? 8 : 0),
                                action: source == nil ? .perform { $0.selectTab(tab.id) } : .splitTab(tab.id)))
                    }
                }
                guard source == nil, !query.isEmpty else { continue }
                if let score = BrowserAddressMatch.textScore(match, in: space.name) {
                    offer(
                        .init(
                            id: "space-\(space.id)", title: space.name, subtitle: "Switch Space",
                            symbol: space.isPrivate ? "eye.slash" : "square.stack",
                            score: score + 10, action: .perform { $0.selectSpace(space.id) }))
                }
                for folder in space.folders {
                    if let score = BrowserAddressMatch.textScore(match, in: folder.title) {
                        offer(
                            .init(
                                id: "folder-\(folder.id)", title: folder.title, subtitle: space.name + " · Folder",
                                symbol: "folder", score: score,
                                action: .perform { store in
                                    store.selectSpace(space.id)
                                    store.updateFolder(folder.id) { $0.isExpanded = true }
                                }))
                    }
                }
            }
            let now = Date()
            search.searchHistory(match, in: session, spaceID: activeSpace.id) { visit, score in
                let age = max(0, now.timeIntervalSince(visit.date) / 86400)
                let rank = score + min(10, Double(visit.count)) + max(0, 10 - age)
                if explicit == nil, results.count == 10, let last = results.last,
                    rank < last.score || (rank == last.score && visit.title >= last.title) { return }
                offer(
                    .init(
                        id: "history-\(visit.id)", title: visit.title, subtitle: visit.url.absoluteString,
                        symbol: "clock", address: visit.url,
                        score: rank,
                        action: .address(visit.url)))
            }
            if source == nil, let number = BrowserCalculation.value(query) {
                offer(
                    .init(
                        id: "calculation", title: number, subtitle: "Copy Result", symbol: "equal", score: 1000,
                        action: .perform { _ in
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(number, forType: .string)
                        }))
            }
        }
        for command in BrowserPaletteCommand.all where source == nil && (commandOnly || !command.requiresCommandMode) {
            if let score = BrowserAddressMatch.textScore(match, in: command.title + " " + command.aliases, allowsFuzzy: commandOnly) {
                offer(
                    .init(
                        id: "command-" + command.title, title: command.title, subtitle: command.shortcut,
                        symbol: command.symbol,
                        score: score + (commandOnly ? 100 : -30), action: .perform(command.action)))
            }
        }
        if let url = explicit {
            results.sort { ranksHigher($0, $1) }
            if !Self.hasHostCompletion(query, for: url, in: results) {
                results = Array(results.lazy.filter { !BrowserURLs.same($0.address, url) }.prefix(10))
                let address = BrowserPaletteResult(
                    id: "address-\(url.absoluteString)", title: url.absoluteString, subtitle: "Open Address",
                    symbol: "arrow.up.right", address: url, score: 500, action: .address(url))
                results.insert(address, at: results.firstIndex { ranksHigher(address, $0) } ?? results.count)
            }
        }
        if !commandOnly, explicit == nil, (1...8).contains(query.count),
            !query.contains(where: \.isWhitespace),
            results.first.map({ $0.address != nil && BrowserAddressMatch.hostScore(match, address: $0.address) == nil }) ?? true,
            let url = preferences.searchProvider.searchURL(query)
        {
            results.insert(
                .init(
                    id: "web-search", title: query, subtitle: preferences.searchProvider.rawValue,
                    symbol: "magnifyingglass", isWebSearch: true, score: (results.first?.score ?? 0) + 1,
                    action: .address(url)),
                at: 0)
        }
        return Array(results.prefix(10))
    }

    private static func hasHostCompletion(_ query: String, for url: URL, in results: [BrowserPaletteResult]) -> Bool {
        guard query.lowercased() == url.host()?.lowercased(), let prefix = BrowserAddressMatch.hostName(url) else { return false }
        return results.contains { result in
            guard let host = BrowserAddressMatch.hostName(result.address), host.hasPrefix(prefix), host != prefix else { return false }
            return host.dropFirst(prefix.count).first != "."
        }
    }
}
