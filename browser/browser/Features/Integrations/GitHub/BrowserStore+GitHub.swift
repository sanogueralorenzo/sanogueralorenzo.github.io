import Foundation

extension BrowserStore {
    /// Reconciliation preserves user renames, tab identities and personal navigation.
    @discardableResult
    func reconcileGitHub(
        _ items: [BrowserGitHubPullRequest], folderID: UUID, in spaceID: UUID, options: GitHubLiveFolderOptions
    ) -> Bool {
        guard let index = session.spaces.firstIndex(where: { $0.id == spaceID }), !session.spaces[index].isPrivate,
            let folder = session.spaces[index].folders.first(where: { $0.id == folderID && $0.kind == .github }),
            folder.githubOptions == options, !session.spaces[index].githubDismissed
        else { return false }
        let dismissed = Set(
            session.archive.filter { $0.spaceID == spaceID && $0.wasDeletedFromLiveFolder == true }.compactMap {
                $0.tab.savedURL ?? $0.tab.url
            })
        let wanted = items.filter { !dismissed.contains($0.url) }
        let urls = Set(wanted.map(\.url))
        let previous = session.spaces[index].tabs.filter { $0.folderID == folderID }
        let expired = previous.filter { !urls.contains($0.savedURL ?? $0.url ?? URL(string: "about:blank")!) }
        let removed = expired.filter {
            BrowserURLs.same($0.url, $0.savedURL) && pages[$0.id]?.isProtectedFromUnloading != true
        }.count
        let added = urls.subtracting(previous.compactMap(\.savedURL)).count
        guard canChangeTabCount(by: added - removed, in: spaceID) else { return false }
        for tab in expired {
            let away = !BrowserURLs.same(tab.url, tab.savedURL)
            // Keep tabs with personal activity when GitHub drops them from the results.
            placeTab(tab.id, as: .current)
            if !away && pages[tab.id]?.isProtectedFromUnloading != true { deleteTab(tab.id, liveFolderRefresh: true) }
        }
        guard let current = session.spaces.firstIndex(where: { $0.id == spaceID }) else { return false }
        var updated = false
        for item in wanted {
            let title = BrowserTab.limitedTitle(item.title)
            if let position = session.spaces[current].tabs.firstIndex(where: {
                $0.folderID == folderID && $0.savedURL == item.url
            }) {
                let tab = session.spaces[current].tabs[position]
                guard tab.title != title, BrowserURLs.same(tab.url, item.url) else { continue }
                session.spaces[current].tabs[position].title = title
            } else {
                var tab = newTab(for: item.url)
                tab.title = title
                tab.savedURL = item.url
                tab.placement = .saved
                tab.folderID = folderID
                session.spaces[current].tabs.append(tab)
            }
            updated = true
        }
        if updated { changed() }
        return true
    }
}

extension BrowserSessionOwner {
    func integration(for spaceID: UUID) -> GitHubFolder {
        if let service = integrations[spaceID] { return service }
        let service = GitHubFolder(spaceID: spaceID, owner: self)
        integrations[spaceID] = service
        return service
    }
}
