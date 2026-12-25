import AppKit

final class GlobeKey {
    var onTap: (() -> Void)?
    private var tap: CFMachPort?
    private var pressedAt: CGEventTimestamp?

    func listen() {
        if !CGPreflightListenEventAccess() { CGRequestListenEventAccess() }
        installTap()
    }

    private func installTap() {
        guard CGPreflightListenEventAccess() else { return retry() }
        let events: [CGEventType] = [.flagsChanged, .keyDown, .keyUp, .leftMouseDown, .rightMouseDown, .otherMouseDown]
        let mask = events.reduce(CGEventMask(1) << NSEvent.EventType.systemDefined.rawValue) { $0 | 1 << $1.rawValue }
        tap = CGEvent.tapCreate(
            tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly,
            eventsOfInterest: mask,
            callback: { _, type, event, context in
                let key = Unmanaged<GlobeKey>.fromOpaque(context!).takeUnretainedValue()
                key.handle(type, event)
                return Unmanaged.passUnretained(event)
            }, userInfo: Unmanaged.passUnretained(self).toOpaque()
        )
        guard let tap else { return retry() }
        CFRunLoopAddSource(CFRunLoopGetMain(), CFMachPortCreateRunLoopSource(nil, tap, 0), .commonModes)
    }

    private func retry() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in self?.installTap() }
    }

    private func handle(_ type: CGEventType, _ event: CGEvent) {
        if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput {
            pressedAt = nil
            if let tap { CGEvent.tapEnable(tap: tap, enable: true) }
            return
        }
        guard type == .flagsChanged, event.getIntegerValueField(.keyboardEventKeycode) == 63,
              event.flags.intersection([.maskCommand, .maskControl, .maskAlternate, .maskShift]).isEmpty else {
            pressedAt = nil
            return
        }
        if event.flags.contains(.maskSecondaryFn) {
            pressedAt = event.timestamp
        } else if let start = pressedAt {
            pressedAt = nil
            if event.timestamp >= start, event.timestamp - start < 500_000_000 { onTap?() }
        }
    }
}
