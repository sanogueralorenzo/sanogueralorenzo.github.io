import AppKit
import ApplicationServices

struct Insertion {
    private let app: NSRunningApplication?
    private let element: AXUIElement?
    private let window: AXUIElement?

    init() {
        app = NSWorkspace.shared.frontmostApplication
        element = Self.focus(app, kAXFocusedUIElementAttribute)
        window = Self.focus(app, kAXFocusedWindowAttribute)
    }

    private static func focus(_ app: NSRunningApplication?, _ key: String) -> AXUIElement? {
        guard let app else { return nil }
        let target = AXUIElementCreateApplication(app.processIdentifier)
        AXUIElementSetMessagingTimeout(target, 0.2)
        var value: CFTypeRef?
        guard AXUIElementCopyAttributeValue(target, key as CFString, &value) == .success,
              let value, CFGetTypeID(value) == AXUIElementGetTypeID() else { return nil }
        return (value as! AXUIElement)
    }

    var secure: Bool {
        guard let element else { return false }
        var value: CFTypeRef?
        AXUIElementCopyAttributeValue(element, kAXSubroleAttribute as CFString, &value)
        return value as? String == kAXSecureTextFieldSubrole
    }

    func insert(_ text: String) -> Bool {
        guard let app, app.isActive, !app.isTerminated, AXIsProcessTrusted(),
              element == Self.focus(app, kAXFocusedUIElementAttribute),
              window == Self.focus(app, kAXFocusedWindowAttribute), !secure else { return false }
        if let element, AXUIElementSetAttributeValue(element, kAXSelectedTextAttribute as CFString,
                                                      text as CFString) == .success { return true }

        let board = NSPasteboard.general
        let initial = board.changeCount
        let original = board.pasteboardItems ?? []
        let sensitive: Set<String> = ["org.nspasteboard.ConcealedType", "org.nspasteboard.TransientType"]
        guard !original.contains(where: { item in item.types.contains { sensitive.contains($0.rawValue) } }),
              let down = CGEvent(keyboardEventSource: nil, virtualKey: 9, keyDown: true),
              let up = CGEvent(keyboardEventSource: nil, virtualKey: 9, keyDown: false) else { return false }
        var saved: [NSPasteboardItem] = []
        for item in original {
            let copy = NSPasteboardItem()
            for type in item.types {
                guard let data = item.data(forType: type), copy.setData(data, forType: type) else { return false }
            }
            saved.append(copy)
        }
        guard app.isActive, board.changeCount == initial else { return false }
        board.clearContents()
        board.setString(text, forType: .string)
        board.setData(Data(), forType: .init("org.nspasteboard.TransientType"))
        let revision = board.changeCount
        down.flags = .maskCommand
        up.flags = .maskCommand
        down.postToPid(app.processIdentifier)
        up.postToPid(app.processIdentifier)
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6) {
            guard board.changeCount == revision else { return }
            board.clearContents()
            if !saved.isEmpty { board.writeObjects(saved) }
        }
        return true
    }
}
