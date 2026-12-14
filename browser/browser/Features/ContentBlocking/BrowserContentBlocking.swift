import Foundation
import WebKit

/// Each uBO Lite instance only sees pages from its Space.
@MainActor
final class BrowserContentBlocking: NSObject, WKWebExtensionControllerDelegate, WKWebExtensionWindow {
    let controller: WKWebExtensionController
    let spaceID: UUID
    private weak var owner: BrowserSessionOwner?
    private let privateSpace: Bool
    private var context: WKWebExtensionContext?
    private var operation: Task<Void, Error>?
    private var enabled = false
    private var startup: CheckedContinuation<[String]?, Error>?
    private var timeout: Task<Void, Never>?
    private let contentStartup: BrowserContentStartup
    private var cache: BrowserContentRuleCache?
    private var cacheBuild: Task<Void, Never>?
    private var cachedRulesets: [String]?
    private var nativeRules: WKContentRuleList?
    private let contentControllers = NSHashTable<WKUserContentController>.weakObjects()

    private static let rulePermissions: [WKWebExtension.Permission] = [
        .declarativeNetRequest, .declarativeNetRequestWithHostAccess,
    ]
    init(spaceID: UUID, owner: BrowserSessionOwner, dataStore: WKWebsiteDataStore) {
        self.spaceID = spaceID
        self.owner = owner
        privateSpace = !dataStore.isPersistent
        contentStartup = owner.contentStartup
        let configuration: WKWebExtensionController.Configuration =
            privateSpace ? .nonPersistent() : .init(identifier: spaceID)
        configuration.defaultWebsiteDataStore = dataStore
        controller = WKWebExtensionController(configuration: configuration)
        super.init()
        controller.delegate = self
    }

    @discardableResult
    func setEnabled(_ value: Bool, restart: Bool = false) -> Task<Void, Error>? {
        guard restart || enabled != value else { return operation }
        enabled = value
        let previous = operation
        previous?.cancel()
        operation = Task { [self] in
            _ = await previous?.result
            try Task.checkCancellation()
            defer { if !Task.isCancelled { operation = nil } }
            do {
                if restart {
                    cacheBuild?.cancel()
                    try unload()
                }
                if value {
                    try await contentStartup.load(for: self)
                } else {
                    try unload()
                }
            } catch {
                if !Task.isCancelled { enabled = !value }
                throw error
            }
        }
        return operation
    }

    func load(_ package: BrowserContentExtension) async throws {
        if context?.isLoaded == true { return }
        cache = nil
        if !privateSpace && owner?.spacePreferences(spaceID).unblockedSites == nil {
            let (cache, entry) = await package.cache(for: spaceID)
            self.cache = cache
            if let (rules, rulesets) = entry {
                do {
                    cachedRulesets = rulesets
                    _ = try await loadExtension(package, cached: true)
                    nativeRules = rules
                    for content in contentControllers.allObjects { content.add(rules) }
                    return
                } catch {
                    try unload()
                }
            }
            cache?.invalidate()
        }
        do {
            if let rulesets = try await loadExtension(package, cached: false), !rulesets.isEmpty {
                buildCache(rulesets: rulesets)
            }
        } catch {
            try? unload()
            throw error
        }
    }

    private func loadExtension(_ package: BrowserContentExtension, cached: Bool) async throws -> [String]? {
        let webExtension = try await package.load(cached ? .cached : .full)
        let context = WKWebExtensionContext(for: webExtension)
        context.uniqueIdentifier = cached ? BrowserContentRuleCache.extensionID : "com.itsbrowser.ubol"
        context.baseURL = URL(string: BrowserContentRuleCache.extensionURL + "/")!
        context.hasAccessToPrivateData = privateSpace
        for permission in webExtension.requestedPermissions where !Self.rulePermissions.contains(permission) {
            context.setPermissionStatus(.grantedExplicitly, for: permission)
        }
        for pattern in webExtension.requestedPermissionMatchPatterns {
            context.setPermissionStatus(.grantedExplicitly, for: pattern)
        }
        self.context = context
        for permission in Self.rulePermissions {
            context.setPermissionStatus(.deniedExplicitly, for: permission)
        }
        return try await withCheckedThrowingContinuation { continuation in
            startup = continuation
            timeout = Task { [weak self] in
                do { try await Task.sleep(for: .seconds(cached ? 4 : 45)) } catch { return }
                self?.finishStartup(.failure(BlockingError("uBlock Origin Lite did not finish starting.")))
            }
            do {
                try controller.load(context)
            } catch {
                finishStartup(.failure(error))
            }
        }
    }

    private func unload() throws {
        if let nativeRules {
            for content in contentControllers.allObjects {
                content.remove(nativeRules)
            }
        }
        nativeRules = nil
        cachedRulesets = nil
        if let context, context.isLoaded { try controller.unload(context) }
        context = nil
    }

    func register(_ content: WKUserContentController) {
        contentControllers.add(content)
        if let nativeRules { content.add(nativeRules) }
    }

    private func buildCache(rulesets: [String]) {
        guard let cache else { return }
        let previous = cacheBuild
        previous?.cancel()
        cacheBuild = Task { [spaceID] in
            await previous?.value
            do {
                try await Task.sleep(for: .seconds(2))
                try await cache.build(rulesets: rulesets, from: spaceID)
            } catch {}
        }
    }

    private func finishStartup(_ result: Result<[String]?, Error>) {
        timeout?.cancel()
        timeout = nil
        let continuation = startup
        startup = nil
        continuation?.resume(with: result)
    }

    func removeData() async {
        _ = await setEnabled(false)?.result
        cacheBuild?.cancel()
        await cacheBuild?.value
        cache?.remove()
        let types = WKWebExtensionController.allExtensionDataTypes
        let records: [WKWebExtension.DataRecord] = await withCheckedContinuation { continuation in
            controller.fetchDataRecords(ofTypes: types) { @Sendable records in
                continuation.resume(returning: records)
            }
        }
        await controller.removeData(ofTypes: types, from: records)
    }

    func webExtensionController(
        _ controller: WKWebExtensionController, sendMessage message: Any,
        toApplicationWithIdentifier applicationIdentifier: String?, for extensionContext: WKWebExtensionContext,
        replyHandler: @escaping (Any?, (any Error)?) -> Void
    ) {
        guard extensionContext === context, applicationIdentifier == "com.itsbrowser",
            let message = message as? [String: String]
        else {
            replyHandler(nil, BlockingError("Unknown content blocking message."))
            return
        }
        switch message["event"] {
        case "prepare":
            let permissions: [WKWebExtension.Permission] = cachedRulesets == nil ? Self.rulePermissions : [.declarativeNetRequestWithHostAccess]
            for permission in permissions {
                extensionContext.setPermissionStatus(.grantedExplicitly, for: permission)
            }
            let sites = owner?.spacePreferences(spaceID).unblockedSites ?? []
            var reply: [String: Any] = ["starting": startup != nil, "exceptions": Array(sites)]
            if let cachedRulesets { reply["cachedRulesets"] = cachedRulesets }
            replyHandler(reply, nil)
            return
        case "ready":
            let rulesets = message["snapshot"].flatMap { try? JSONDecoder().decode([String].self, from: Data($0.utf8)) }
            if let rulesets, !BrowserContentExtensionPatches.requiredRulesets.allSatisfy(rulesets.contains) {
                finishStartup(.failure(BlockingError("uBlock Origin Lite did not enable the required filters.")))
            } else {
                finishStartup(.success(rulesets))
            }
        case "invalidate":
            if startup == nil {
                cacheBuild?.cancel()
                cache?.invalidate()
            }
        case "error":
            finishStartup(.failure(BlockingError(message["message"] ?? "uBlock Origin Lite could not start.")))
        default:
            replyHandler(nil, BlockingError("Unknown content blocking message."))
            return
        }
        replyHandler(true, nil)
    }

    func webExtensionController(
        _ controller: WKWebExtensionController, openWindowsFor context: WKWebExtensionContext
    ) -> [any WKWebExtensionWindow] { [self] }

    func tabs(for context: WKWebExtensionContext) -> [any WKWebExtensionTab] {
        owner?.pages.values.filter { $0.spaceID == spaceID }.map { $0 as any WKWebExtensionTab } ?? []
    }

    func activeTab(for context: WKWebExtensionContext) -> (any WKWebExtensionTab)? {
        guard let owner, let id = owner.activeWindowID, let store = owner.contexts[id],
            store.activeSpace.id == spaceID else { return nil }
        return store.activePage
    }

    func isPrivate(for context: WKWebExtensionContext) -> Bool { privateSpace }

    private struct BlockingError: LocalizedError {
        let errorDescription: String?
        init(_ message: String) { errorDescription = message }
    }
}

extension BrowserStore {
    func contentBlocker(for spaceID: UUID) -> BrowserContentBlocking {
        owner.contentBlocker(for: spaceID)
    }

    func reloadContentBlocking(in spaceID: UUID? = nil) {
        for page in pages.values where spaceID == nil || page.spaceID == spaceID {
            page.reloadAfterContentBlocking()
        }
    }
}

extension BrowserSessionOwner {
    func prewarmContentBlocking(in spaceID: UUID) {
        if spacePreferences(spaceID).blocksContent {
            contentBlocker(for: spaceID).setEnabled(true)
        }
    }

    func contentBlocker(for spaceID: UUID) -> BrowserContentBlocking {
        if let blocker = contentBlockers[spaceID] { return blocker }
        let blocker = BrowserContentBlocking(spaceID: spaceID, owner: self, dataStore: profile(for: spaceID))
        contentBlockers[spaceID] = blocker
        return blocker
    }
}
