import Foundation

final class BrowserAddressMatch {
    let title: String
    let address: URL?
    private let host: String?
    private lazy var foldedTitle = Self.folded(title)
    private lazy var foldedAddress = Self.folded(address?.absoluteString ?? "")

    init(title: String, address: URL?) {
        self.title = title
        self.address = address
        host = Self.hostName(address).map(Self.folded)
    }

    static func hostName(_ address: URL?) -> String? {
        guard let host = address?.host()?.lowercased() else { return nil }
        return host.hasPrefix("www.") ? String(host.dropFirst(4)) : host
    }

    func score(_ query: String) -> Double? {
        if let host, let score = Self.hostScore(query, host: host) { return score }
        let a = Self.foldedScore(query, in: foldedTitle)
        let b = Self.foldedScore(query, in: foldedAddress)
        if let a, let b { return max(a, b) }
        return a ?? b
    }

    static func hostScore(_ query: String, address: URL?) -> Double? {
        hostName(address).map(folded).flatMap { hostScore(query, host: $0) }
    }

    private static func hostScore(_ query: String, host: String) -> Double? {
        if host == query { return 280 }
        if host.hasPrefix(query) { return 260 }
        if host.split(separator: ".").dropLast().contains(where: { $0.hasPrefix(query) }) { return 250 }
        return nil
    }

    static func folded(_ text: String) -> String {
        let uppercase = UInt8(ascii: "A")...UInt8(ascii: "Z")
        if text.utf8.allSatisfy({ $0 < 128 && !uppercase.contains($0) }) { return text }
        return text.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: .current)
    }

    static func textScore(_ query: String, in text: String, allowsFuzzy: Bool = false) -> Double? {
        foldedScore(query, in: folded(text), allowsFuzzy: allowsFuzzy)
    }

    private static func foldedScore(_ query: String, in text: String, allowsFuzzy: Bool = false) -> Double? {
        guard !query.isEmpty else { return 0 }
        if text == query { return 200 }
        if text.hasPrefix(query) { return 150 - Double(text.count - query.count) * 0.05 }
        var start = text.startIndex
        while let range = text.range(of: query, range: start..<text.endIndex) {
            let preceding = range.lowerBound == text.startIndex ? nil : text[text.index(before: range.lowerBound)]
            if allowsFuzzy || preceding.map({ !$0.isLetter && !$0.isNumber }) != false {
                return 100 - Double(text.distance(from: text.startIndex, to: range.lowerBound)) * 0.3
            }
            start = text.index(after: range.lowerBound)
        }
        guard allowsFuzzy else { return nil }
        var cursor = text.startIndex
        var gap = 0
        for character in query {
            guard let index = text[cursor...].firstIndex(of: character) else { return nil }
            gap += text.distance(from: cursor, to: index)
            cursor = text.index(after: index)
        }
        return max(0, 45 - Double(gap))
    }
}
