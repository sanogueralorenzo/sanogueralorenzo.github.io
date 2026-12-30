import AppKit
import SwiftUI

private struct Update: Decodable {
    struct Route: Decodable { let provider, project: String }
    struct Approval: Decodable { let id, text: String }
    let state: String
    let route: Route?
    let approval: Approval?
    let url, progress, answer, message: String?
}

@MainActor
final class Delegation: ObservableObject {
    static let executable = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".local/bin/agent-run")
    static var installed: Bool { FileManager.default.isExecutableFile(atPath: executable.path) }

    @Published private(set) var title = "Agent"
    @Published private(set) var status = ""
    @Published private(set) var link: URL?
    @Published private(set) var active = false
    @Published fileprivate var approval: Update.Approval?
    private var input: FileHandle?
    private var stopping = false
    private lazy var panel: NSPanel = {
        let panel = NSPanel(contentRect: .zero, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.level = .floating
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.contentView = NSHostingView(rootView: AgentCard(job: self))
        return panel
    }()

    func start(_ text: String) {
        guard !active else { return }
        stopping = false
        active = true
        title = "Agent"
        status = "Starting…"
        link = nil
        let screen = NSScreen.screens.first { $0.frame.contains(NSEvent.mouseLocation) } ?? NSScreen.main
        if let frame = screen?.visibleFrame {
            panel.setFrame(NSRect(x: frame.maxX - 396, y: frame.minY + 62, width: 380, height: 174), display: true)
        }
        panel.orderFrontRegardless()
        Task {
            defer {
                try? input?.close()
                input = nil
                approval = nil
                active = false
            }
            do {
                if stopping { status = "Stopped"; return }
                let process = Process()
                let pipe = Pipe(), output = Pipe()
                process.executableURL = Self.executable
                process.arguments = ["--stdio"]
                process.currentDirectoryURL = FileManager.default.homeDirectoryForCurrentUser
                var env = ProcessInfo.processInfo.environment
                env["PATH"] = Codex.executablePaths.joined(separator: ":")
                process.environment = env
                process.standardInput = pipe
                process.standardOutput = output
                process.standardError = FileHandle.nullDevice
                try process.run()
                input = pipe.fileHandleForWriting
                _ = fcntl(pipe.fileHandleForWriting.fileDescriptor, F_SETNOSIGPIPE, 1)
                try write(["prompt": text])
                for try await line in output.fileHandleForReading.bytes.lines {
                    let event = try JSONDecoder().decode(Update.self, from: Data(line.utf8))
                    if let route = event.route { title = "\(route.provider) · \(route.project)" }
                    if let value = event.url, let url = URL(string: value), ["codex", "claude"].contains(url.scheme) {
                        link = url
                    }
                    if stopping && ["working", "started"].contains(event.state) { continue }
                    approval = event.approval
                    switch event.state {
                    case "done": status = event.answer ?? "Done"; return
                    case "stopped": status = "Stopped"; return
                    case "error": status = event.message ?? "Agent failed."; return
                    default: status = event.progress ?? "Working…"
                    }
                }
                status = "Agent disconnected. Check the session before retrying."
            } catch {
                status = "Couldn’t run Agent. \(error.localizedDescription)"
            }
        }
    }

    private func write(_ message: Any) throws {
        guard let input else { throw CocoaError(.fileWriteUnknown) }
        try input.write(contentsOf: JSONSerialization.data(withJSONObject: message, options: [.fragmentsAllowed]) + Data([10]))
    }

    func decide(_ allow: Bool) {
        guard let approval else { return }
        self.approval = nil
        do { try write(["approve": ["id": approval.id, "allow": allow]]) }
        catch { stop() }
    }

    func stop() {
        if !active { panel.orderOut(nil); return }
        stopping = true
        status = "Stopping…"
        approval = nil
        try? write("stop")
        try? input?.close()
    }
}

private struct AgentCard: View {
    @ObservedObject var job: Delegation

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Image(systemName: "waveform")
                Text(job.title).font(.headline).lineLimit(1)
                Spacer()
                if let link = job.link {
                    Button("Open session") { NSWorkspace.shared.open(link) }.buttonStyle(.link)
                }
            }
            ScrollView {
                Text(verbatim: job.approval?.text ?? job.status)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .textSelection(.enabled)
            }
            HStack {
                if job.approval != nil {
                    Text("Approval requested").font(.caption)
                    Button("Deny") { job.decide(false) }
                    Button("Allow once") { job.decide(true) }
                }
                Spacer()
                Button(job.active ? "Stop" : "Dismiss") { job.stop() }
            }
        }
        .padding(16)
        .frame(width: 380, height: 174)
        .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
    }
}
