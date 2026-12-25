import AgentRemote
import BackgroundTasks
import UIKit
import UserNotifications

final class Results: NSObject, UNUserNotificationCenterDelegate {
    private let center = UNUserNotificationCenter.current()
    private let refreshID = "com.sanogueralorenzo.agentremote.results"
    private let defaults = UserDefaults.standard
    private weak var device: DeviceServices?
    private var open: ((String) -> Void)?
    private var pending: String?
    private var watches = [String: ResultWatch]()
    private var background = UIBackgroundTaskIdentifier.invalid
    private var refresh: BGTask?
    private var waiting: [String] {
        get { defaults.stringArray(forKey: "waiting") ?? [] }
        set { defaults.set(newValue, forKey: "waiting") }
    }

    func start(_ device: DeviceServices) {
        self.device = device
        center.delegate = self
        BGTaskScheduler.shared.register(forTaskWithIdentifier: refreshID, using: .main) { task in
            self.refresh = task
            task.expirationHandler = { DispatchQueue.main.async { self.suspend() } }
            self.resume()
        }
        NotificationCenter.default.addObserver(self, selector: #selector(resume),
            name: UIApplication.didBecomeActiveNotification, object: nil)
    }

    func bind(_ handler: ((String) -> Void)?) {
        open = handler
        if let handler, let pending {
            self.pending = nil
            handler(pending)
        }
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, didReceive response: UNNotificationResponse,
                                withCompletionHandler finish: @escaping () -> Void) {
        DispatchQueue.main.async {
            defer { finish() }
            guard response.actionIdentifier == UNNotificationDefaultActionIdentifier,
                  let key = response.notification.request.content.userInfo["thread"] as? String else { return }
            if let open = self.open { open(key) } else { self.pending = key }
        }
    }

    func userNotificationCenter(_ center: UNUserNotificationCenter, willPresent notification: UNNotification,
                                withCompletionHandler finish: @escaping (UNNotificationPresentationOptions) -> Void) {
        finish([.banner, .list])
    }

    func view(_ key: String) {
        center.requestAuthorization(options: [.alert, .sound]) { _, _ in }
        center.removeDeliveredNotifications(withIdentifiers: [key])
        watches.removeValue(forKey: key)?.cancel()
        waiting.removeAll { $0 == key }
        finishIfIdle()
    }

    func watch(_ key: String) {
        guard let device, watches[key] == nil else { return }
        if !waiting.contains(key) { waiting.append(key) }
        guard UIApplication.shared.isProtectedDataAvailable else {
            finishIfIdle()
            return
        }
        if background == .invalid && refresh == nil {
            background = UIApplication.shared.beginBackgroundTask { self.suspend() }
        }
        let watch = ResultWatch(phone: device)
        watches[key] = watch
        watch.start(key: key) { [weak self, weak watch] alert, done in
            guard let self, let watch, self.watches[key] === watch else { return }
            if done.boolValue { self.waiting.removeAll { $0 == key } }
            if let alert, self.defaults.string(forKey: key) != alert.event {
                let content = UNMutableNotificationContent()
                content.title = alert.title
                content.body = alert.preview
                content.sound = .default
                content.userInfo = ["thread": key]
                self.center.add(UNNotificationRequest(identifier: key, content: content, trigger: nil))
                self.defaults.set(alert.event, forKey: key)
            }
            self.watches[key] = nil
            self.finishIfIdle()
        }
    }

    @objc private func resume() {
        for key in waiting { watch(key) }
        finishIfIdle()
    }

    private func suspend() {
        watches.values.forEach { $0.cancel() }
        watches.removeAll()
        finishIfIdle()
    }

    private func finishIfIdle() {
        guard watches.isEmpty else { return }
        if waiting.isEmpty { BGTaskScheduler.shared.cancel(taskRequestWithIdentifier: refreshID) }
        else { try? BGTaskScheduler.shared.submit(BGAppRefreshTaskRequest(identifier: refreshID)) }
        refresh?.setTaskCompleted(success: true)
        refresh = nil
        if background != .invalid {
            UIApplication.shared.endBackgroundTask(background)
            background = .invalid
        }
    }

    func clear() {
        waiting = []
        pending = nil
        suspend()
        center.removeAllDeliveredNotifications()
    }
}
