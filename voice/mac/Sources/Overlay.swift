import AppKit

final class Overlay: NSPanel {
    private let meter = Meter()
    private let spinner = NSImageView()
    private let message = NSTextField(labelWithString: "")
    private let retry = NSButton()
    private let dismiss = NSButton()
    var onRetry: (() -> Void)?
    var onDismiss: (() -> Void)?

    init() {
        super.init(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        backgroundColor = .clear
        isOpaque = false
        hasShadow = true
        level = .statusBar
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary, .ignoresCycle]
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        appearance = NSAppearance(named: .darkAqua)
        let pill = NSView()
        contentView = pill
        pill.wantsLayer = true
        pill.layer?.backgroundColor = NSColor(white: 0.105, alpha: 0.98).cgColor
        pill.layer?.cornerRadius = 15
        pill.layer?.borderColor = NSColor.white.withAlphaComponent(0.14).cgColor
        pill.layer?.borderWidth = 0.75
        spinner.image = NSImage(systemSymbolName: "circle.dotted", accessibilityDescription: "Transcribing")
        spinner.contentTintColor = .white
        spinner.wantsLayer = true
        message.font = .systemFont(ofSize: 12, weight: .medium)
        message.lineBreakMode = .byTruncatingTail
        for (button, icon, label, action) in [
            (retry, "arrow.clockwise", "Retry", #selector(retryClicked)),
            (dismiss, "xmark", "Dismiss", #selector(dismissClicked))
        ] {
            button.image = NSImage(systemSymbolName: icon, accessibilityDescription: label)
            button.isBordered = false
            button.target = self
            button.action = action
            button.toolTip = label
        }
        for child in [meter, spinner, message, retry, dismiss] as [NSView] { pill.addSubview(child) }
    }

    @objc private func retryClicked() { onRetry?() }
    @objc private func dismissClicked() { onDismiss?() }

    private func present(width: CGFloat, error: Bool = false) {
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        guard let frame = screen?.visibleFrame else { return }
        ignoresMouseEvents = !error
        setFrame(NSRect(x: round(frame.midX - width / 2), y: frame.minY + 14, width: width, height: error ? 32 : 30),
                 display: true)
        spinner.layer?.removeAllAnimations()
        for v in contentView?.subviews ?? [] { v.isHidden = true }
        orderFrontRegardless()
    }

    func hide() {
        spinner.layer?.removeAllAnimations()
        orderOut(nil)
    }

    func listen() {
        present(width: 72)
        meter.frame = NSRect(x: 8, y: 7, width: 56, height: 16)
        meter.isHidden = false
        meter.reset()
        meter.setAccessibilityLabel("Listening")
    }

    func update(_ level: CGFloat) { meter.update(level) }

    func wait() {
        present(width: 72)
        spinner.frame = NSRect(x: 28, y: 7, width: 16, height: 16)
        spinner.isHidden = false
        let turn = CABasicAnimation(keyPath: "transform.rotation.z")
        turn.fromValue = 0
        turn.toValue = -2 * Double.pi
        turn.duration = 1
        turn.repeatCount = .infinity
        spinner.layer?.anchorPoint = CGPoint(x: 0.5, y: 0.5)
        spinner.layer?.position = CGPoint(x: 36, y: 15)
        spinner.layer?.add(turn, forKey: "spin")
    }

    func show(_ text: String, canRetry: Bool = false, warning: Bool = true) {
        message.stringValue = text
        message.textColor = warning ? .systemRed : .white
        let font = message.font ?? NSFont.systemFont(ofSize: 12)
        let width = (text as NSString).size(withAttributes: [.font: font]).width
        let size = min(canRetry ? 236 : 252, ceil(width) + 6)
        present(width: size + (canRetry ? 68 : 44), error: true)
        message.frame = NSRect(x: 13, y: 8, width: size, height: 16)
        message.isHidden = false
        retry.frame = NSRect(x: 17 + size, y: 6, width: 20, height: 20)
        retry.isHidden = !canRetry
        dismiss.frame = NSRect(x: frame.width - 27, y: 6, width: 20, height: 20)
        dismiss.isHidden = false
    }
}

private final class Meter: NSView {
    private var levels = Array(repeating: CGFloat.zero, count: 14)

    func reset() {
        levels = levels.map { _ in 0 }
        needsDisplay = true
    }

    func update(_ level: CGFloat) {
        levels.removeFirst()
        levels.append(level)
        needsDisplay = true
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.setFill()
        for (i, level) in levels.enumerated() {
            let height = 2 + round(level * 14)
            let bar = NSRect(x: 1 + CGFloat(i) * 4, y: (bounds.height - height) / 2, width: 2, height: height)
            NSBezierPath(roundedRect: bar, xRadius: 1, yRadius: 1).fill()
        }
    }
}
