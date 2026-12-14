import Foundation
import Observation

/// The Space's cookie store supports fetching while its GitHub tabs sleep.
@MainActor
@Observable
final class GitHubFolder {
    let spaceID: UUID
    private(set) var itemCount = 0
    private(set) var lastFetched: Date?
    private(set) var repositories: [String] = []
    private(set) var isSignedIn = false
    private(set) var isLoading = false
    private(set) var error: String?
    @ObservationIgnored private weak var owner: BrowserSessionOwner?
    let session: BrowserGitHubSession
    @ObservationIgnored private let client = BrowserGitHubClient()
    @ObservationIgnored private var refreshTask: Task<Void, Never>?

    init(spaceID: UUID, owner: BrowserSessionOwner) {
        self.spaceID = spaceID
        self.owner = owner
        session = BrowserGitHubSession(store: owner.profile(for: spaceID)) { [weak owner] in
            owner?.session.spaces.contains { $0.id == spaceID && !$0.isPrivate } == true
        }
        session.onChange = { [weak self] in self?.requestRefresh() }
    }

    func requestRefresh() {
        refreshTask?.cancel()
        refreshTask = Task { [weak self] in
            do {
                try await Task.sleep(for: .milliseconds(600))
                while let delay = await self?.refresh() {
                    try await Task.sleep(for: delay)
                }
            } catch {}
        }
    }

    func invalidate() {
        refreshTask?.cancel()
        session.invalidate()
    }

    private func refresh() async -> Duration? {
        guard let owner, !Task.isCancelled else { return nil }
        let signedIn = await session.isSignedIn()
        guard !Task.isCancelled, let index = owner.session.spaces.firstIndex(where: { $0.id == spaceID }),
            !owner.session.spaces[index].isPrivate, !owner.session.spaces[index].githubDismissed
        else { return nil }
        isSignedIn = signedIn
        defer { if !Task.isCancelled { isLoading = false } }
        do {
            if signedIn { try owner.addFolder(github: true, in: spaceID) }
            guard signedIn, let folder = owner.session.spaces[index].folders.first(where: { $0.kind == .github }),
                folder.githubOptions.hasFilters
            else {
                itemCount = 0
                error = nil
                return nil
            }
            isLoading = true
            let result = try await client.read(from: session, options: folder.githubOptions)
            guard !Task.isCancelled, let store = owner.contexts.values.first(where: { !$0.isClosed }) else { return nil }
            guard store.reconcileGitHub(result, folderID: folder.id, in: spaceID, options: folder.githubOptions) else {
                error = "Couldn’t update the GitHub folder."
                return .seconds(60)
            }
            itemCount = result.count
            repositories = Array(Set(result.map(\.repository) + folder.githubOptions.excludedRepositories)).sorted()
            lastFetched = Date()
            error = nil
            return .seconds(60 * min(480, max(1, folder.githubOptions.intervalMinutes)))
        } catch {
            guard !Task.isCancelled else { return nil }
            if case BrowserGitHubFailure.notSignedIn = error {
                let signedIn = await session.isSignedIn()
                guard !Task.isCancelled else { return nil }
                if !signedIn {
                    itemCount = 0
                    isSignedIn = false
                    self.error = nil
                    return nil
                }
            }
            self.error = "Couldn’t refresh GitHub"
            return .seconds(60)
        }
    }
}
