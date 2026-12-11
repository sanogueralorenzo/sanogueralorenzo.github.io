import Cocoa

@main
final class AppDelegate: NSObject, NSApplicationDelegate {
    static func main() throws {
        if CommandLine.arguments.dropFirst().first == "--pair" {
            let group = Bundle.main.object(forInfoDictionaryKey: "PairingGroup") as! String
            guard let folder = FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: group) else {
                throw CocoaError(.fileNoSuchFile)
            }
            umask(0o077)
            let data = FileHandle.standardInput.readDataToEndOfFile()
            try data.write(to: folder.appendingPathComponent("pairing.json"), options: .atomic)
            return
        }
        _ = NSApplicationMain(CommandLine.argc, CommandLine.unsafeArgv)
    }

    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool {
        true
    }
}
