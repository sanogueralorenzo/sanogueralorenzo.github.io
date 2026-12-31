import AppKit
import WebKit
import UserNotifications

@MainActor
final class Workspace: NSObject, UNUserNotificationCenterDelegate {
    private var client: SessionView?
    private(set) var active = false
    private var window: NSWindow?
    private var host: SessionHost?
    private var starting: Task<SessionHost, Error>?
    private var alerts: Task<Void, Never>?

    func show(session: String? = nil) {
        Task {
            do {
                _ = try await connect()
                present()
                if let session { client?.open(session) }
            } catch {
                let alert = NSAlert()
                alert.messageText = "Couldn’t open Sessions"
                alert.informativeText = error.localizedDescription
                alert.runModal()
            }
        }
    }

    private func present() {
        guard let client else { return }
        if window == nil {
            let panel = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 800, height: 680),
                                 styleMask: [.titled, .closable, .resizable, .miniaturizable],
                                 backing: .buffered, defer: false)
            panel.title = "Sessions"
            panel.minSize = NSSize(width: 400, height: 420)
            panel.isReleasedWhenClosed = false
            panel.center()
            window = panel
        }
        if window?.contentView !== client.browser { window?.contentView = client.browser }
        window?.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
    }

    private func connect() async throws -> SessionHost {
        if let host, host.running { return host }
        if starting == nil { starting = Task.detached { try SessionHost() } }
        defer { starting = nil }
        let launched = try await starting!.value
        if host !== launched {
            client?.close()
            host = launched
            client = SessionView(host: launched)
            listen()
        }
        return launched
    }

    func selected() async throws -> (session: String, title: String) {
        try await connect().selected()
    }

    func send(_ text: String, replyTo session: String?, failed: @escaping (Error) -> Void) {
        guard !active else { return failed(AgentError("A task is already being sent.")) }
        active = true
        Task {
            defer { active = false }
            do {
                let server = try await connect()
                present()
                let key = try await server.send(text, replyTo: session)
                client?.open(key)
            } catch {
                failed(error)
            }
        }
    }

    private func listen() {
        alerts?.cancel()
        guard let host else { return }
        let center = UNUserNotificationCenter.current()
        center.delegate = self
        Task {
            if await center.notificationSettings().authorizationStatus == .notDetermined {
                _ = try? await center.requestAuthorization(options: [.alert, .sound])
            }
        }
        alerts = Task {
            while !Task.isCancelled && host.running {
                do {
                    let (bytes, _) = try await host.http.bytes(for: host.request("events"))
                    for try await line in bytes.lines {
                        try Task.checkCancellation()
                        if line.isEmpty { continue }
                        let event = try JSONDecoder().decode([String: String].self, from: Data(line.utf8))
                        let notice = UNMutableNotificationContent()
                        notice.sound = .default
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
        [.banner, .list, .sound]
    }

    nonisolated func userNotificationCenter(_ center: UNUserNotificationCenter,
                                             didReceive response: UNNotificationResponse) async {
        let session = response.notification.request.content.userInfo["session"] as? String
        await show(session: session)
    }

    func close() {
        alerts?.cancel()
        client?.close()
        client = nil
        host = nil
    }
}
