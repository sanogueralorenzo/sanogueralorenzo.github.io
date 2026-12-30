import AppKit

enum DictationMode {
    case regular, shorten, delegate
}

final class Hotkey {
    var toggle: ((DictationMode) -> Void)?
    var cancel: (() -> Void)?
    private var monitor: Any?
    private var pending: DictationMode?

    func listen() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = NSEvent.addGlobalMonitorForEvents(matching: [.flagsChanged, .keyDown]) { [weak self] event in
            self?.handle(event)
        }
    }

    func handle(_ event: NSEvent) {
        let flags = event.modifierFlags
        if event.type == .keyDown {
            pending = nil
            if event.keyCode == 53 { cancel?() }
        } else if !flags.intersection([.command, .shift]).isEmpty || flags.contains([.control, .option]) {
            pending = nil
        } else if event.keyCode == 63 {
            if flags.contains(.function) {
                pending = flags.contains(.option) ? .delegate : flags.contains(.control) ? .shorten : .regular
            } else if let mode = pending {
                pending = nil
                toggle?(mode)
            }
        } else if (event.keyCode == 58 || event.keyCode == 61) && pending != nil {
            pending = .delegate
        } else if (event.keyCode == 59 || event.keyCode == 62) && pending != nil {
            pending = .shorten
        } else {
            pending = nil
        }
    }

    deinit {
        if let monitor { NSEvent.removeMonitor(monitor) }
    }
}
