import Foundation

struct BrowserSpacePreferences: Codable, Equatable {
    var blocksContent = true
    var unblockedSites: Set<String>?
    var historyRetention = BrowserDataRetention.forever
    var archiveRetention = BrowserDataRetention.forever
    var downloadRetention = BrowserDataRetention.forever
}

extension BrowserSessionOwner {
    func spacePreferences(_ id: UUID) -> BrowserSpacePreferences {
        session.spaces.first { $0.id == id }?.browsingPreferences
            ?? BrowserSpacePreferences(blocksContent: session.preferences.blocksContent)
    }
}

extension BrowserStore {
    func spacePreferences(_ id: UUID) -> BrowserSpacePreferences { owner.spacePreferences(id) }

    func updateSpacePreferences(_ id: UUID, _ update: (inout BrowserSpacePreferences) -> Void) {
        guard let index = session.spaces.firstIndex(where: { $0.id == id }) else { return }
        let previous = spacePreferences(id)
        var value = previous
        update(&value)
        session.spaces[index].browsingPreferences = value
        if previous.blocksContent != value.blocksContent {
            reloadContentBlocking(in: id)
        } else if previous.unblockedSites != value.unblockedSites && value.blocksContent {
            contentBlocker(for: id).setEnabled(true, restart: true)
            if activeSpace.id == id { activePage?.reloadAfterContentBlocking() }
        }
        owner.sweepExpiredRecords()
        changed()
    }

}
