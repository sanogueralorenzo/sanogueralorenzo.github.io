import Foundation

struct Transcript: Codable, Identifiable {
    let id: UUID
    let time: Date
    let text: String
}

@MainActor
final class Transcripts: ObservableObject {
    private let path = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("Agent/Transcripts.json")
    @Published private(set) var entries: [Transcript]?
    @Published private(set) var error: String?

    init() {
        if let data = try? Data(contentsOf: path) { entries = try? JSONDecoder().decode([Transcript].self, from: data) }
    }

    func remember(_ text: String) {
        guard let entries else { return }
        save([Transcript(id: UUID(), time: Date(), text: text)] + entries.prefix(49))
    }

    func save(_ items: [Transcript]?) {
        do {
            if let items {
                var directory = path.deletingLastPathComponent()
                try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                        attributes: [.posixPermissions: 0o700])
                var values = URLResourceValues()
                values.isExcludedFromBackup = true
                try directory.setResourceValues(values)
                try JSONEncoder().encode(items).write(to: path, options: .atomic)
                try FileManager.default.setAttributes([.posixPermissions: 0o600], ofItemAtPath: path.path)
            } else {
                try FileManager.default.removeItem(at: path)
            }
            entries = items
            error = nil
        } catch {
            self.error = error.localizedDescription
        }
    }
}
