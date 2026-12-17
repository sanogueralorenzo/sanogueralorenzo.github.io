import AppKit

final class Hotkey {
    var toggle: (() -> Void)?
    var cancel: (() -> Void)?
    private var monitor: Any?
    private var pending = false

    func listen() {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = NSEvent.addGlobalMonitorForEvents(matching: [.flagsChanged, .keyDown]) { [weak self] event in
            guard let self else { return }
            if event.type == .flagsChanged && event.keyCode == 63 {
                let down = event.modifierFlags.contains(.function)
                let tap = pending && !down
                pending = down && event.modifierFlags.intersection([.command, .control, .option, .shift]).isEmpty
                if tap { toggle?() }
            } else {
                pending = false
                if event.type == .keyDown && event.keyCode == 53 { cancel?() }
            }
        }
    }

    deinit {
        if let monitor { NSEvent.removeMonitor(monitor) }
    }
}
