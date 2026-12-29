import AppKit

final class Overlay: NSPanel {
    private let meter = Meter()
    private let spinner = Spinner()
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
        spinner.wantsLayer = true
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
        for child in [meter, spinner, message, actionButton, dismiss] as [NSView] { pill.addSubview(child) }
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
        spinner.layer?.removeAllAnimations()
        for v in contentView?.subviews ?? [] { v.isHidden = true }
        orderFrontRegardless()
    }

    func hide() {
        spinner.layer?.removeAllAnimations()
        orderOut(nil)
    }

    private func label(_ text: String, x: CGFloat) {
        message.stringValue = text
        message.textColor = .white
        message.sizeToFit()
        message.setFrameOrigin(NSPoint(x: x, y: round((frame.height - message.frame.height) / 2)))
        message.isHidden = false
    }

    func listen(_ mode: DictationMode) {
        let width: CGFloat = mode == .ramble ? 126 : 72
        present(width: width)
        if mode == .ramble { label("Ramble", x: 68) }
        meter.frame = NSRect(x: 8, y: 7, width: 56, height: 16)
        meter.isHidden = false
        meter.reset()
        if !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion {
            let expand = CABasicAnimation(keyPath: "transform")
            let origin = CATransform3DMakeTranslation((width - 40) / 2, 0, 0)
            expand.fromValue = CATransform3DScale(origin, 40 / width, 8.0 / 30, 1)
            expand.toValue = CATransform3DIdentity
            expand.duration = 0.16
            expand.timingFunction = CAMediaTimingFunction(controlPoints: 0.77, 0, 0.175, 1)
            contentView?.layer?.add(expand, forKey: "expand")
        }
        meter.setAccessibilityLabel("Listening")
    }

    func update(_ level: CGFloat) { meter.update(level) }

    func wait(shortening: Bool = false) {
        present(width: shortening ? 126 : 72)
        if shortening { label("Shortening…", x: 34) }
        spinner.setAccessibilityLabel(shortening ? "Shortening" : "Transcribing")
        spinner.frame = NSRect(x: shortening ? 12 : 28, y: 7, width: 16, height: 16)
        spinner.isHidden = false
        guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion else { return }
        let turn = CABasicAnimation(keyPath: "transform.rotation.z")
        turn.fromValue = 0
        turn.toValue = -2 * Double.pi
        turn.duration = 1
        turn.repeatCount = .infinity
        spinner.layer?.anchorPoint = CGPoint(x: 0.5, y: 0.5)
        spinner.layer?.position = CGPoint(x: spinner.frame.midX, y: 15)
        spinner.layer?.add(turn, forKey: "spin")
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

private final class Spinner: NSView {
    override func draw(_ dirtyRect: NSRect) {
        let arc = NSBezierPath()
        arc.lineWidth = bounds.width / 12
        let center = NSPoint(x: bounds.midX, y: bounds.midY)
        let radius = bounds.width * 7 / 24
        arc.appendArc(withCenter: center, radius: radius, startAngle: 90, endAngle: 180)
        NSColor.white.withAlphaComponent(0.2).setStroke()
        arc.stroke()
        arc.removeAllPoints()
        arc.appendArc(withCenter: center, radius: radius, startAngle: 180, endAngle: 450)
        NSColor.white.withAlphaComponent(0.65).setStroke()
        arc.stroke()
    }
}

private final class Meter: NSView {
    private let weights: [CGFloat] = [0.64, 0.88, 1, 1, 0.82, 0.58]
    private var levels = [CGFloat](repeating: 0, count: 6)
    private var started = 0.0
    private var previous = 0.0
    private var reduceMotion = false

    func reset() {
        started = CACurrentMediaTime()
        previous = started
        reduceMotion = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        levels = weights.map { _ in 0 }
        needsDisplay = true
    }

    func update(_ level: CGFloat) {
        let now = CACurrentMediaTime()
        let delta = min(now - previous, 1.0 / 15)
        previous = now
        for i in levels.indices {
            let phase = CGFloat(i)
            let wave = sin((now - started) * (4.6 + 0.71 * phase) + 1.67 * phase)
            let target = level * weights[i] * (reduceMotion ? 0.8 : 0.72 + 0.28 * wave)
            let response = target > levels[i] ? 0.04 : 0.16
            levels[i] += (target - levels[i]) * (1 - exp(-delta / response))
        }
        needsDisplay = true
    }

    private func pulse(_ t: Double) -> CGFloat {
        guard !reduceMotion, t > 0, t < 0.53 else { return 0 }
        if t < 0.18 { return (1 - cos(.pi * t / 0.18)) / 2 }
        if t < 0.23 { return 1 }
        return (1 + cos(.pi * (t - 0.23) / 0.30)) / 2
    }

    override func draw(_ dirtyRect: NSRect) {
        NSColor.white.setFill()
        let time = 2 * (previous - started)
        for (index, level) in levels.enumerated() {
            let height = 3 + (bounds.height - 3) * max(level, pulse(time - Double(index) * 0.055))
            let x = bounds.midX - 13.5 + CGFloat(index) * 5
            let bar = NSRect(x: x, y: (bounds.height - height) / 2, width: 2, height: height)
            NSBezierPath(roundedRect: bar, xRadius: 1, yRadius: 1).fill()
        }
    }
}
