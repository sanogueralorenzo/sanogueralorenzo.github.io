import AppKit

final class VoiceIndicator: NSView {
    private var mode: DictationMode?
    private var timer: Timer?
    private var started = 0.0
    private var reveal: CGFloat = 1
    private var sample = 0
    private var peaks = [CGFloat](repeating: 0, count: 4)
    private var levels = [CGFloat](repeating: 0, count: 4)
    private var reduceMotion = false

    override var isFlipped: Bool { true }

    func start(_ mode: DictationMode? = nil) {
        self.mode = mode
        started = CACurrentMediaTime()
        reduceMotion = NSWorkspace.shared.accessibilityDisplayShouldReduceMotion
        reveal = reduceMotion ? 1 : 0
        isHidden = false
        needsDisplay = true
        let label = switch mode {
        case nil: "Listening"
        case .regular: "Transcribing"
        case .shorten: "Shortening"
        case .delegate: "Sending task"
        case .reply: "Sending reply"
        }
        setAccessibilityLabel(label)
        guard mode != nil, !reduceMotion else { return }
        let tick = Timer(timeInterval: 1.0 / 30, repeats: true) { [weak self] _ in
            MainActor.assumeIsolated { self?.needsDisplay = true }
        }
        timer = tick
        RunLoop.main.add(tick, forMode: .common)
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        sample = 0
        for i in levels.indices {
            peaks[i] = 0
            levels[i] = 0
        }
    }

    func update(_ level: CGFloat) {
        let elapsed = CACurrentMediaTime() - started
        let next = Int(elapsed / 0.063)
        if next != sample {
            for i in 0..<3 { peaks[i] = peaks[i + 1] }
            sample = next
        }
        peaks[3] = min(1, level)
        for i in levels.indices {
            let delta = peaks[i] - levels[i]
            if delta == 0 { continue }
            levels[i] = abs(delta) < 0.01 ? peaks[i] : levels[i] + delta * 0.55
            needsDisplay = true
        }
        if reveal < 1 {
            reveal = ease(elapsed / 0.15)
            needsDisplay = true
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        let t = CACurrentMediaTime() - started
        NSColor.white.setFill()
        switch mode {
        case nil:
            NSColor.white.withAlphaComponent(reveal).setFill()
            for (index, level) in levels.enumerated() {
                let h = reveal * (6 + level * 12)
                let bar = NSRect(x: 8.25 + CGFloat(index) * 5.5, y: 15 - h / 2, width: 3, height: h)
                NSBezierPath(roundedRect: bar, xRadius: 1.5, yRadius: min(h / 2, 1.5)).fill()
            }
        case .regular:
            for i in 0..<3 {
                let y = 15 - 2.6 * wave(t, index: i, delay: 0.1125, duration: 0.475)
                NSBezierPath(ovalIn: NSRect(x: 8.68 + CGFloat(i) * 7.2, y: y - 2.12, width: 4.24, height: 4.24)).fill()
            }
        case .shorten:
            let inset = 2.5 * (reduceMotion ? 1 : ease(t / 0.35))
            let pulse = reduceMotion ? 0 : sin(.pi * max(0, t - 0.35) / 1.6)
            NSColor.white.withAlphaComponent(1 - 0.32 * pulse * pulse).setFill()
            for (i, width) in [17.0, 14.5, 10.5].enumerated() {
                let line = NSRect(x: 8.2 + inset, y: 8.2 + CGFloat(i) * 5.5, width: width + 2.6 - 2 * inset, height: 2.6)
                NSBezierPath(roundedRect: line, xRadius: 1.3, yRadius: 1.3).fill()
            }
        case .delegate, .reply:
            Self.bubble.fill()
            for i in 0..<3 {
                let alpha = 0.44 + 0.56 * wave(t, index: i, delay: 0.135, duration: 0.46)
                NSColor.black.withAlphaComponent(alpha).setFill()
                NSBezierPath(ovalIn: NSRect(x: 11.75 + CGFloat(i) * 4.75, y: 12.65, width: 3, height: 3)).fill()
            }
        }
    }

    private func ease(_ value: CGFloat) -> CGFloat {
        let x = min(1, max(0, value))
        return x * x * (3 - 2 * x)
    }

    private func wave(_ t: Double, index: Int, delay: Double, duration: Double) -> CGFloat {
        if reduceMotion { return 0 }
        let phase = (t / 1.2).truncatingRemainder(dividingBy: 1)
        let amplitude = sin(.pi * min(1, max(0, (phase - Double(index) * delay) / duration)))
        return amplitude * amplitude
    }

    private static let bubble: NSBezierPath = {
        let path = NSBezierPath(roundedRect: NSRect(x: 7.7, y: 6.7, width: 20.6, height: 14.5), xRadius: 6.5, yRadius: 6.5)
        path.move(to: NSPoint(x: 11.7, y: 19))
        path.line(to: NSPoint(x: 19, y: 19))
        path.line(to: NSPoint(x: 10.6, y: 24.5))
        path.close()
        return path
    }()
}
