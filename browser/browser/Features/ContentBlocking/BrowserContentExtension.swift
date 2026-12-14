import Foundation
import WebKit

@MainActor
final class BrowserContentExtension {
    enum Variant: String, CaseIterable {
        case full
        case cached
    }

    private let package: BrowserContentPackage
    private let profile: URL
    private let directory: URL
    private var extensions: [Variant: Task<WKWebExtension, Error>] = [:]
    private var buildingDefaults = false
    private var prepared: Task<URL, Error>?

    init(profile: URL, package: BrowserContentPackage) {
        self.profile = profile
        self.package = package
        directory = profile.appendingPathComponent("ContentBlocking/Extension", isDirectory: true)
    }

    func cache(for id: UUID) async -> (BrowserContentRuleCache?, BrowserContentRuleCache.Entry?) {
        let hash = package.manifest.sha256
        let local = BrowserContentRuleCache(profile: profile, packageHash: hash, spaceID: id)
        if let entry = await local?.load(for: id) { return (local, entry) }
        guard let shared = BrowserContentRuleCache(profile: profile, packageHash: hash) else { return (local, nil) }
        let fresh = BrowserContentRuleCache.canUseDefaultRules(in: id)
        if let entry = await shared.load(for: fresh ? nil : id) {
            return (fresh ? local : shared, entry)
        }
        if fresh && !buildingDefaults {
            buildingDefaults = true
            return (shared, nil)
        }
        return (local, nil)
    }

    func load(_ variant: Variant) async throws -> WKWebExtension {
        if let task = extensions[variant] { return try await task.value }
        let task = Task {
            let url = try await prepare().appendingPathComponent(variant.rawValue, isDirectory: true)
            let webExtension = try await WKWebExtension(resourceBaseURL: url)
            guard webExtension.version == package.manifest.version
            else { throw CocoaError(.fileReadCorruptFile) }
            return webExtension
        }
        extensions[variant] = task
        do {
            return try await task.value
        } catch {
            extensions[variant] = nil
            throw error
        }
    }

    private func prepare() async throws -> URL {
        if let prepared { return try await prepared.value }
        let package = package
        let directory = directory
        let task = Task.detached(priority: .userInitiated) {
            let version = BrowserContentPackage.digest(Data((package.manifest.sha256 + "/sites").utf8))
            return try Self.unpack(package.archive, into: directory, version: version)
        }
        prepared = task
        do {
            return try await task.value
        } catch {
            prepared = nil
            throw error
        }
    }

    private nonisolated static func unpack(_ archive: URL, into directory: URL, version: String) throws -> URL {
        let files = FileManager.default
        let destination = directory.appendingPathComponent(version, isDirectory: true)
        if Variant.allCases.allSatisfy({ variant in
            files.isReadableFile(atPath: destination.appendingPathComponent(variant.rawValue + "/manifest.json").path)
                && files.isReadableFile(atPath: destination.appendingPathComponent(variant.rawValue + "/js/browser-startup.js").path)
        }) {
            return destination
        }

        try files.createDirectory(at: directory, withIntermediateDirectories: true, attributes: [.posixPermissions: 0o700])
        let staging = directory.appendingPathComponent(".unpacking-\(UUID().uuidString)", isDirectory: true)
        try files.createDirectory(at: staging, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        defer { try? files.removeItem(at: staging) }

        let full = staging.appendingPathComponent(Variant.full.rawValue, isDirectory: true)
        let cached = staging.appendingPathComponent(Variant.cached.rawValue, isDirectory: true)
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
        process.arguments = ["-x", "-k", archive.path, full.path]
        process.standardError = FileHandle.nullDevice
        try process.run()
        process.waitUntilExit()
        guard process.terminationStatus == 0 else { throw CocoaError(.fileReadCorruptFile) }

        try BrowserContentExtensionPatches.configure(in: full)
        try files.linkItem(at: full, to: cached)
        let manifest = cached.appendingPathComponent("manifest.json")
        try files.removeItem(at: manifest)
        try files.moveItem(at: cached.appendingPathComponent("manifest-cached.json"), to: manifest)
        if files.fileExists(atPath: destination.path) { try files.removeItem(at: destination) }
        try files.moveItem(at: staging, to: destination)
        if let entries = try? files.contentsOfDirectory(at: directory, includingPropertiesForKeys: nil) {
            for entry in entries where entry.lastPathComponent != version {
                let name = entry.lastPathComponent
                if name.hasPrefix(".unpacking-") || (name.count == 64 && name.allSatisfy(\.isHexDigit)) {
                    try? files.removeItem(at: entry)
                }
            }
        }
        return destination
    }
}
