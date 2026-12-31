import AppKit

enum DictationMode {
    case regular, shorten, delegate, reply

    var usesSessions: Bool { self == .delegate || self == .reply }
}

final class Hotkey {
    var toggle: ((DictationMode) -> Void)?
    var cancel: (() -> Void)?
    private var monitor: Any?
    private var local: Any?
    private var pending: DictationMode?

    func listen() {
        guard monitor == nil else { return }
        local = NSEvent.addLocalMonitorForEvents(matching: [.flagsChanged, .keyDown]) { [weak self] event in
            self?.handle(event)
            return event
        }
        monitor = NSEvent.addGlobalMonitorForEvents(matching: [.flagsChanged, .keyDown]) { [weak self] event in
            self?.handle(event)
        }
    }

    func handle(_ event: NSEvent) {
        let flags = event.modifierFlags
        if event.type == .keyDown {
            pending = nil
            if event.keyCode == 53 { cancel?() }
            return
        }
        if event.keyCode == 63 && !flags.contains(.function) {
            let mode = pending
            pending = nil
            if let mode { toggle?(mode) }
            return
        }
        guard event.keyCode == 63 || pending != nil else { return }
        switch flags.intersection([.command, .shift, .control, .option]) {
        case []: if event.keyCode == 63 { pending = .regular }
        case .control: pending = .shorten
        case .option: pending = .delegate
        case .shift: pending = .reply
        default: pending = nil
        }
    }

    deinit {
        if let local { NSEvent.removeMonitor(local) }
        if let monitor { NSEvent.removeMonitor(monitor) }
    }
}
