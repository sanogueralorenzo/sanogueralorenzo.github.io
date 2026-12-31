import Foundation

struct Transcript: Identifiable {
    let id = UUID()
    let time = Date()
    let text: String
}

@MainActor
final class Transcripts: ObservableObject {
    @Published private(set) var entries: [Transcript]? =
        UserDefaults.standard.bool(forKey: "voiceHistory") ? [] : nil

    func enable(_ enabled: Bool) {
        UserDefaults.standard.set(enabled, forKey: "voiceHistory")
        entries = enabled ? [] : nil
    }

    func remember(_ text: String) {
        guard let entries else { return }
        self.entries = [Transcript(text: text)] + entries.prefix(49)
    }
}
