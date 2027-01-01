import AppKit

final class Overlay: NSPanel {
    private let indicator = VoiceIndicator(frame: NSRect(x: 18, y: 0, width: 36, height: 30))
    private let message = NSTextField(labelWithString: "")
    private let actionButton = NSButton()
    private let dismiss = NSButton()
    var onAction: (() -> Void)?
    var onDismiss: (() -> Void)?

    init() {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        level = .floating
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        appearance = NSAppearance(named: .darkAqua)
        let pill = NSView()
        contentView = pill
        pill.wantsLayer = true
        pill.layer?.backgroundColor = NSColor.black.cgColor
        pill.layer?.cornerRadius = 15
        pill.layer?.borderColor = NSColor.white.withAlphaComponent(0.064).cgColor
        pill.layer?.borderWidth = 1
        message.font = .systemFont(ofSize: 12, weight: .medium)
        message.lineBreakMode = .byTruncatingTail
        for (button, icon, label, action) in [
            (actionButton, "arrow.clockwise", "Retry", #selector(actionClicked)),
            (dismiss, "xmark", "Dismiss", #selector(dismissClicked))
        ] {
            button.image = NSImage(systemSymbolName: icon, accessibilityDescription: label)
            button.isBordered = false
            button.target = self
            button.action = action
            button.toolTip = label
        }
        for child in [indicator, message, actionButton, dismiss] as [NSView] { pill.addSubview(child) }
    }

    @objc private func actionClicked() { onAction?() }
    @objc private func dismissClicked() { onDismiss?() }

    private func present(width: CGFloat, error: Bool = false) {
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        guard let frame = screen?.visibleFrame else { return }
        ignoresMouseEvents = !error
        contentView?.layer?.cornerRadius = error ? 16 : 15
        setFrame(NSRect(x: round(frame.midX - width / 2), y: frame.minY + 16, width: width, height: error ? 32 : 30),
                 display: true)
        indicator.stop()
        for v in contentView?.subviews ?? [] { v.isHidden = true }
        orderFrontRegardless()
    }

    func hide() {
        indicator.stop()
        message.stringValue = ""
        orderOut(nil)
    }

    func listen(replyTo title: String?) {
        message.stringValue = title.map { "Reply to " + $0 } ?? ""
        let labelWidth = min(260, ceil(message.intrinsicContentSize.width) + 6)
        let width: CGFloat = title == nil ? 72 : 84 + labelWidth
        present(width: width)
        if title != nil {
            message.textColor = .white
            message.frame = NSRect(x: 72, y: 7, width: labelWidth, height: 16)
            message.isHidden = false
        }
        indicator.start()
    }

    func update(_ level: CGFloat) { indicator.update(level) }

    func wait(for mode: DictationMode) {
        present(width: 72)
        indicator.start(mode)
    }

    func show(_ text: String, canRetry: Bool = false, canCopy: Bool = false, warning: Bool = true) {
        let hasAction = canRetry || canCopy
        let label = canCopy ? "Copy" : "Retry"
        actionButton.image = NSImage(systemSymbolName: canCopy ? "doc.on.doc" : "arrow.clockwise", accessibilityDescription: label)
        actionButton.toolTip = label
        message.stringValue = text
        message.textColor = warning ? .systemRed : .white
        let font = message.font ?? NSFont.systemFont(ofSize: 12)
        let width = (text as NSString).size(withAttributes: [.font: font]).width
        let size = min(hasAction ? 236 : 252, ceil(width) + 6)
        present(width: size + (hasAction ? 68 : 44), error: true)
        message.frame = NSRect(x: 13, y: 8, width: size, height: 16)
        message.isHidden = false
        actionButton.frame = NSRect(x: 17 + size, y: 6, width: 20, height: 20)
        actionButton.isHidden = !hasAction
        dismiss.frame = NSRect(x: frame.width - 27, y: 6, width: 20, height: 20)
        dismiss.isHidden = false
    }
}
