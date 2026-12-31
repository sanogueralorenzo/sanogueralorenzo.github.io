import AppKit
import SwiftUI
import WebKit
import UserNotifications

enum Area: String, CaseIterable {
    case sessions = "Sessions", voice = "Voice", settings = "Settings"
}

@MainActor
final class Workspace: NSObject, ObservableObject, UNUserNotificationCenterDelegate {
    let history = Transcripts()
    @Published var area: Area = .voice
    @Published var client: SessionView?
    @Published var problem: String?
    @Published var active = false
    @Published var notifications = UserDefaults.standard.bool(forKey: "sessionAlerts")
    @Published var warning: String?
    private var window: NSWindow?
    private var host: SessionHost?
    private var starting: Task<SessionHost, Error>?
    private var alerts: Task<Void, Never>?
    weak var voice: Voice?

    func show(_ area: Area, session: String? = nil) {
        if window == nil, let voice {
            let panel = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 800, height: 680),
                                 styleMask: [.titled, .closable, .resizable, .miniaturizable],
                                 backing: .buffered, defer: false)
            panel.title = "Agent"
            panel.isReleasedWhenClosed = false
            panel.contentView = NSHostingView(rootView: Dashboard(workspace: self, voice: voice, history: history))
            panel.center()
            panel.setFrameAutosaveName("Agent")
            window = panel
            UNUserNotificationCenter.current().delegate = self
        }
        self.area = area
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        if area == .sessions {
            Task {
                do {
                    _ = try await connect()
                    if let session { client?.open(session) }
                } catch { problem = error.localizedDescription }
            }
        }
    }

    private func connect() async throws -> SessionHost {
        if let host, host.running { return host }
        problem = nil
        if starting == nil { starting = Task.detached { try SessionHost() } }
        defer { starting = nil }
        let launched = try await starting!.value
        if host !== launched {
            client?.close()
            host = launched
            client = SessionView(host: launched, remember: history.remember)
            listen()
        }
        return launched
    }

    func start(_ text: String) {
        guard !active else { return }
        active = true
        show(.sessions)
        Task {
            defer { active = false }
            do {
                let server = try await connect()
                let session = try await server.delegate(text)
                client?.open(session)
            } catch {
                problem = error.localizedDescription
                voice?.recover(text)
            }
        }
    }

    func setAlerts(_ enabled: Bool) {
        Task {
            do {
                if enabled {
                    let granted = try await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound])
                    guard granted else { throw AgentError("Allow notifications in System Settings.") }
                }
                warning = nil
                notifications = enabled
                UserDefaults.standard.set(enabled, forKey: "sessionAlerts")
                listen()
            } catch { warning = error.localizedDescription }
        }
    }

    private func listen() {
        alerts?.cancel()
        guard notifications, let host else { return }
        alerts = Task {
            while !Task.isCancelled && host.running {
                do {
                    let (bytes, _) = try await URLSession.shared.bytes(for: host.request("events"))
                    for try await line in bytes.lines {
                        try Task.checkCancellation()
                        if line.isEmpty { continue }
                        let event = try JSONDecoder().decode([String: String].self, from: Data(line.utf8))
                        let notice = UNMutableNotificationContent()
                        notice.title = event["status"] ?? "Agent"
                        notice.body = event["title"] ?? ""
                        notice.userInfo = event
                        let request = UNNotificationRequest(identifier: event["id"] ?? UUID().uuidString,
                                                            content: notice, trigger: nil)
                        try await UNUserNotificationCenter.current().add(request)
                    }
                } catch { if Task.isCancelled { return } }
                try? await Task.sleep(for: .seconds(5))
            }
        }
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter,
                                             willPresent notification: UNNotification) async -> UNNotificationPresentationOptions {
        [.banner, .list]
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter,
                                             didReceive response: UNNotificationResponse) async {
        let session = response.notification.request.content.userInfo["session"] as? String
        await show(.sessions, session: session)
    }

    func close() {
        alerts?.cancel()
        client?.close()
        client = nil
        host = nil
    }
}

private struct Browser: NSViewRepresentable {
    let view: WKWebView
    func makeNSView(context: Context) -> WKWebView { view }
    func updateNSView(_ view: WKWebView, context: Context) {}
}

private struct Dashboard: View {
    @ObservedObject var workspace: Workspace
    @ObservedObject var voice: Voice
    @ObservedObject var history: Transcripts

    var body: some View {
        VStack(spacing: 0) {
            Picker("Agent", selection: Binding(get: { workspace.area }, set: { workspace.show($0) })) {
                ForEach(Area.allCases, id: \.self) { Text($0.rawValue).tag($0) }
            }.pickerStyle(.segmented).labelsHidden().frame(width: 330).padding(12)
            Divider()
            switch workspace.area {
            case .sessions:
                if let error = workspace.problem {
                    VStack {
                        Text(error).textSelection(.enabled)
                        if workspace.client == nil { Text("Check ~/.agent/config.json and your provider setup. Voice works without Sessions.") }
                        Button("Reconnect") { workspace.problem = nil; workspace.show(.sessions) }
                    }.padding()
                } else if workspace.active { ProgressView("Starting task…").padding() }
                if let client = workspace.client {
                    Browser(view: client.browser).id(ObjectIdentifier(client)).frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    if workspace.problem == nil { ProgressView("Starting Sessions…").padding() }
                    Spacer()
                }
            case .voice:
                Form {
                    Section("Voice") {
                        LabeledContent("Dictate or finish", value: "Fn")
                        LabeledContent("Shorten and insert", value: "Fn + Control")
                        LabeledContent("Start or send a task", value: "Fn + Option")
                        LabeledContent("Cancel", value: "Esc")
                        HStack {
                            Button(voice.recording ? "Send task" : "Record task") { voice.delegateTask() }
                                .disabled(workspace.active || voice.authenticated != true)
                            if voice.recording { Button("Cancel") { voice.cancel() } }
                        }
                    }
                    account
                    Section("Transcriptions") {
                        if let entries = history.entries {
                            if entries.isEmpty { Text("Your next transcript will appear here.") }
                            ForEach(entries) { item in
                                VStack(alignment: .leading, spacing: 5) {
                                    Text(item.time.formatted()).font(.caption).foregroundStyle(.secondary)
                                    Text(item.text).textSelection(.enabled)
                                }
                            }
                        } else { Text("History is off. Enable it in Settings to save text on this Mac.") }
                    }
                }.formStyle(.grouped)
            case .settings:
                Form {
                    account
                    Section("Privacy") {
                        Toggle("Save transcription history", isOn: Binding(get: { history.entries != nil },
                            set: { history.save($0 ? [] : nil) }))
                        Text("Keep the last 50 transcripts on this Mac. Turning this off deletes them. No audio is saved.")
                        if history.entries != nil { Button("Clear history") { history.save([]) } }
                        if let error = history.error { Text(error).foregroundStyle(.red) }
                    }
                    Section("Sessions") {
                        Toggle("Notify when a task finishes or needs approval", isOn: Binding(
                            get: { workspace.notifications }, set: workspace.setAlerts))
                        if let warning = workspace.warning { Text(warning).foregroundStyle(.red) }
                        Text("Sessions use the local Agent configuration in ~/.agent/config.json.")
                    }
                }.formStyle(.grouped)
            }
        }.frame(minWidth: 460, minHeight: 450)
    }

    @ViewBuilder private var account: some View {
        Section("Dictation setup") {
            if voice.authenticated == true { Label("Signed in with Codex", systemImage: "checkmark.circle") }
            else if voice.loggingIn { Text("Finish sign-in in your browser.") }
            else {
                if let error = voice.authError { Text(error) }
                Button("Sign in with Codex") { voice.login() }
            }
            HStack {
                Button("Microphone access") { voice.microphone() }
                Button("Accessibility access") { voice.access() }
            }
            Text("Recordings go to OpenAI for transcription. Shortening sends the text separately. No computer pairing is required.")
                .foregroundStyle(.secondary)
        }
    }
}
