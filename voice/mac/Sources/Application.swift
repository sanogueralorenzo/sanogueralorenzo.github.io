import AppKit

@main
struct Application {
    @MainActor static func main() {
        let app = NSApplication.shared
        let delegate = Voice()
        app.setActivationPolicy(.accessory)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}
