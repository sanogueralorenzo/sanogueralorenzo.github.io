import AppKit

@main
struct Application {
    @MainActor static func main() {
        let app = NSApplication.shared
        let delegate = Voice()
        app.setActivationPolicy(.accessory)
        let menu = NSMenu()
        let application = NSMenuItem()
        menu.addItem(application)
        application.submenu = NSMenu()
        application.submenu?.addItem(withTitle: "Quit Agent", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let edit = NSMenuItem()
        menu.addItem(edit)
        edit.submenu = NSMenu(title: "Edit")
        for (title, action, key) in [("Undo", "undo:", "z"), ("Redo", "redo:", "Z"), ("Cut", "cut:", "x"),
                                     ("Copy", "copy:", "c"), ("Paste", "paste:", "v"), ("Select All", "selectAll:", "a")] {
            edit.submenu?.addItem(withTitle: title, action: Selector(action), keyEquivalent: key)
        }
        app.mainMenu = menu
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}
