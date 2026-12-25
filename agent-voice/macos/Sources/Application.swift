import AppKit
import AVFoundation
import WebRTC
import OSLog

@main
final class Application: NSObject, NSApplicationDelegate {
    private let key = GlobeKey()
    private var session: Conversation?
    private let termination = DispatchSource.makeSignalSource(signal: SIGTERM, queue: .main)

    static func main() {
        let app = NSApplication.shared
        let delegate = Application()
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        signal(SIGPIPE, SIG_IGN)
        signal(SIGTERM, SIG_IGN)
        termination.setEventHandler { NSApp.terminate(nil) }
        termination.resume()
        RTCInitializeSSL()
        RTCSetMinDebugLogLevel(.none)
        key.onTap = { [weak self] in self?.toggle() }
        key.listen()
        Logger(subsystem: "io.github.sanogueralorenzo.agent-voice", category: "call")
            .notice("Listening for Fn. Input Monitoring granted: \(CGPreflightListenEventAccess())")
        NSWorkspace.shared.notificationCenter.addObserver(
            self, selector: #selector(stop), name: NSWorkspace.willSleepNotification, object: nil
        )
    }

    private func toggle() {
        Logger(subsystem: "io.github.sanogueralorenzo.agent-voice", category: "call").notice("Fn tap")
        guard session == nil else { return stop() }
        let call = Conversation()
        session = call
        call.onEnd = { [weak self] in self?.session = nil }
        AVCaptureDevice.requestAccess(for: .audio) { [weak call] granted in
            DispatchQueue.main.async {
                if granted { call?.start() } else { call?.stop() }
            }
        }
    }

    @objc private func stop() {
        session?.stop()
    }

    func applicationWillTerminate(_ notification: Notification) {
        stop()
        RTCCleanupSSL()
    }
}
