import Foundation

struct Transcript: Identifiable {
    let id = UUID()
    let time = Date()
    let text: String
}

@MainActor
final class Transcripts: ObservableObject {
    @Published var entries: [Transcript]?

    func remember(_ text: String) {
        guard let entries else { return }
        self.entries = [Transcript(text: text)] + entries.prefix(49)
    }
}
