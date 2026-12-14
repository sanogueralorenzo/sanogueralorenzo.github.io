import Foundation

@MainActor
final class BrowserContentStartup {
    private let profile: URL
    private let packages: BrowserContentPackages
    private let download = BrowserContentPackageDownload()
    private var preparation: Task<BrowserContentExtension, Error>?

    init(profile: URL) {
        self.profile = profile
        packages = BrowserContentPackages(profile: profile)
    }

    func load(for blocker: BrowserContentBlocking) async throws {
        if let preparation {
            try await blocker.load(preparation.value)
            return
        }
        let task = Task { try await prepare(for: blocker) }
        preparation = task
        let package: BrowserContentExtension
        do {
            package = try await task.value
        } catch {
            preparation = nil
            throw error
        }
        try await blocker.load(package)
    }

    private func prepare(for blocker: BrowserContentBlocking) async throws -> BrowserContentExtension {
        let (active, pending) = await packages.available()
        let candidate: BrowserContentPackage
        if let pending {
            candidate = pending
        } else if let active {
            Task { await checkForUpdate(active.manifest) }
            return BrowserContentExtension(profile: profile, package: active)
        } else {
            candidate = try await stage(download.latest())
        }

        let package = BrowserContentExtension(profile: profile, package: candidate)
        do {
            try await blocker.load(package)
        } catch {
            await packages.select(active)
            guard let active else { throw error }
            NSLog("Content blocking update failed: %@", error.localizedDescription)
            return BrowserContentExtension(profile: profile, package: active)
        }
        await packages.select(candidate)
        return package
    }

    private func checkForUpdate(_ active: BrowserContentPackage.Manifest) async {
        do {
            let release = try await download.latest()
            guard release.sha256 != active.upstreamSHA256,
                release.version.compare(active.version, options: .numeric) != .orderedAscending
            else { return }
            _ = try await stage(release)
        } catch {
            NSLog("Content blocking update could not be downloaded: %@", error.localizedDescription)
        }
    }

    private func stage(_ release: BrowserContentRelease) async throws -> BrowserContentPackage {
        let data = try await download.fetch(release)
        return try await packages.stage(release, data: data)
    }
}
