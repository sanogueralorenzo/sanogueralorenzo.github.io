import AppKit
import AVFoundation

@MainActor
final class Voice: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let overlay = Overlay()
    private let hotkey = Hotkey()
    private let menu = NSMenu()
    private let workspace = Workspace()
    private var capture: (recorder: Recording, taskOnly: Bool)?
    private var timer: Timer?
    private var pendingClip: (audio: Data, mode: DictationMode)?
    private var pendingText: String?
    private var transcription: Task<Void, Never>?
    private var dismissal: Task<Void, Never>?
    private var authenticated: Bool?
    private var checking = false
    private var loggingIn = false
    private var authError: String?
    private var trusted = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        workspace.voice = self
        menu.delegate = self
        item.menu = menu
        icon("waveform")
        overlay.onDismiss = { [weak self] in self?.cancel() }
        overlay.onAction = { [weak self] in
            guard let self else { return }
            if self.pendingText != nil { self.copyText() } else { self.send(retrying: true) }
        }
        hotkey.toggle = { [weak self] mode in self?.toggle(mode) }
        hotkey.cancel = { [weak self] in self?.cancel() }
        checkAccess()
        refreshAccount()
        if configured { workspace.show() }
        Timer.scheduledTimer(withTimeInterval: 3, repeats: true) { [weak self] _ in
            Task { @MainActor in self?.checkAccess() }
        }
    }

    private func checkAccess() {
        let current = AXIsProcessTrusted()
        if current && !trusted { hotkey.listen() }
        trusted = current
    }

    private var chatGPTOpen: Bool {
        !NSRunningApplication.runningApplications(withBundleIdentifier: "com.openai.codex").isEmpty
    }

    private func icon(_ name: String) {
        let image = NSImage(systemSymbolName: name, accessibilityDescription: "Agent")
        image?.isTemplate = true
        item.button?.image = image
        item.button?.toolTip = "Agent"
    }

    private func add(_ title: String, _ action: Selector? = nil) {
        let entry = menu.addItem(withTitle: title, action: action, keyEquivalent: "")
        entry.target = self
    }

    private var config: URL {
        FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent(".agent/config.json")
    }

    private var configured: Bool { FileManager.default.fileExists(atPath: config.path) }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        if configured { add("Sessions", #selector(openSessions)) }
        add(configured ? "Edit Configuration…" : "Set Up Sessions…", #selector(configuration))
        menu.addItem(.separator())
        let shortcuts = NSMenu()
        for (label, keys) in [("Dictate", "fn"), ("Shorten", "fn ⌃"), ("Delegate", "fn ⌥"), ("Cancel", "esc")] {
            let item = shortcuts.addItem(withTitle: label, action: nil, keyEquivalent: "")
            let style = NSMutableParagraphStyle()
            style.tabStops = [NSTextTab(textAlignment: .right, location: 150)]
            item.attributedTitle = NSAttributedString(string: label + "\t" + keys, attributes: [.paragraphStyle: style])
        }
        menu.addItem(withTitle: "Voice Shortcuts", action: nil, keyEquivalent: "").submenu = shortcuts
        if !trusted { add("Allow Accessibility…", #selector(access)) }
        if AVCaptureDevice.authorizationStatus(for: .audio) != .authorized {
            add("Allow Microphone…", #selector(microphone))
        }
        if chatGPTOpen { add("Fn paused while ChatGPT is open") }
        if capture != nil || transcription != nil || pendingClip != nil {
            add("Cancel Dictation", #selector(cancel))
        }
        if loggingIn {
            add("Waiting for browser login…")
        } else if let authError {
            add(authError)
            add("Check again", #selector(refreshAccount))
        } else if authenticated == false {
            add("Sign in with Codex…", #selector(login))
        } else if authenticated == nil {
            add("Checking Codex…")
        }
        if pendingText != nil {
            menu.addItem(.separator())
            add("Copy last dictation", #selector(copyText))
            add("Discard dictation", #selector(discard))
        }
        menu.addItem(.separator())
        menu.addItem(withTitle: "Quit Agent", action: #selector(quit), keyEquivalent: "q").target = self
    }

    @objc private func openSessions() {
        workspace.show()
    }

    @objc private func configuration() {
        if configured {
            NSWorkspace.shared.open([config], withApplicationAt: URL(fileURLWithPath: "/System/Applications/TextEdit.app"),
                                    configuration: NSWorkspace.OpenConfiguration())
        } else {
            NSWorkspace.shared.open(URL(string: "https://github.com/sanogueralorenzo/sanogueralorenzo.github.io/tree/main/agent#session-hosts")!)
        }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows: Bool) -> Bool {
        if configured { workspace.show() } else { item.button?.performClick(nil) }
        return true
    }

    func recover(_ text: String) {
        pendingText = text
        notice("Couldn’t confirm delivery · Copy task", warning: false)
    }

    func menuDidClose(_ menu: NSMenu) {
        if authenticated != true && !loggingIn && capture == nil && transcription == nil { refreshAccount() }
    }

    @objc private func refreshAccount() {
        guard !checking && !loggingIn else { return }
        checking = true
        Task {
            defer { checking = false }
            do {
                authenticated = try await Task.detached { try Codex.signedIn() }.value
                authError = nil
            } catch {
                authenticated = false
                authError = error.localizedDescription
            }
        }
    }

    @objc func login() {
        guard !loggingIn else { return }
        loggingIn = true
        Task {
            do {
                try await Task.detached { try Codex.login() }.value
                notice("Signed in", warning: false)
            } catch { notice("Login did not finish") }
            loggingIn = false
            refreshAccount()
        }
    }

    @objc func access() {
        let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true]
        _ = AXIsProcessTrustedWithOptions(options as CFDictionary)
    }

    @objc func microphone() {
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined {
            AVCaptureDevice.requestAccess(for: .audio) { _ in }
        } else {
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")!)
        }
    }

    private func toggle(_ mode: DictationMode) {
        guard transcription == nil else { return }
        if capture != nil { finish(mode); return }
        let taskOnly = mode == .delegate
        guard !loggingIn, taskOnly ? !workspace.active : (mode == .regular && !chatGPTOpen) else { return }
        cancel()
        guard authenticated == true else {
            refreshAccount()
            notice(authError ?? "Log in from the Agent menu")
            return
        }
        guard taskOnly || AXIsProcessTrusted() else { notice("Allow Accessibility in the Agent menu"); return }
        guard AVCaptureDevice.authorizationStatus(for: .audio) == .authorized else {
            microphone()
            return
        }
        guard taskOnly || Insertion()?.secure == false else { notice("Private field · dictation paused"); return }
        do {
            capture = (try Recording(), taskOnly)
            overlay.listen()
            icon("record.circle.fill")
            let tick = Timer(timeInterval: 1.0 / 30, repeats: true) { [weak self] _ in
                Task { @MainActor in
                    guard let self, let recorder = self.capture?.recorder else { return }
                    if !recorder.active { self.notice("Recording interrupted"); return }
                    if recorder.elapsed >= 600 { self.finish(.regular); return }
                    self.overlay.update(recorder.level)
                }
            }
            timer = tick
            RunLoop.main.add(tick, forMode: .common)
        } catch { notice(error.localizedDescription) }
    }

    private func finish(_ mode: DictationMode) {
        guard let capture else { return }
        if capture.taskOnly && mode != .delegate {
            notice("Task cancelled · use Fn + Option to delegate", warning: false)
            return
        }
        stopCapture()
        do {
            guard let clip = try capture.recorder.finish() else { cancel(); return }
            pendingClip = (clip, mode)
            send()
        } catch { notice(error.localizedDescription) }
    }

    private func stopCapture() {
        timer?.invalidate()
        timer = nil
        capture = nil
    }

    private func transcribePending() async throws -> String? {
        guard let (audio, mode) = pendingClip else { return nil }
        return try await Codex().transcribe(audio, shorten: mode == .shorten)
    }

    private func send(retrying: Bool = false) {
        guard let mode = pendingClip?.mode, transcription == nil else { return }
        dismissal?.cancel()
        let target = mode == .delegate ? nil : Insertion()
        overlay.wait()
        icon("ellipsis.circle")
        transcription = Task {
            do {
                guard !Task.isCancelled, let text = try await transcribePending() else { return }
                guard !Task.isCancelled else { return }
                guard !text.isEmpty else {
                    if retrying { notice("No transcript was returned") } else { cancel() }
                    return
                }
                pendingClip = nil
                if mode == .delegate {
                    cancel()
                    if workspace.active { recover(text) } else { workspace.start(text) }
                    return
                }
                overlay.hide()
                let inserted = await target?.insert(text) == true
                guard !Task.isCancelled else { return }
                cancel()
                if !inserted {
                    pendingText = text
                    notice("Couldn’t paste · Copy text", warning: false)
                }
            } catch {
                guard !Task.isCancelled else { return }
                transcription = nil
                if case VoiceError.login = error {
                    authenticated = false
                    notice(error.localizedDescription)
                } else {
                    notice(error.localizedDescription, retry: true)
                }
            }
        }
    }

    private func notice(_ text: String, retry: Bool = false, warning: Bool = true) {
        stopCapture()
        if !retry { pendingClip = nil }
        dismissal?.cancel()
        icon("waveform")
        overlay.show(text, canRetry: retry, canCopy: pendingText != nil, warning: warning)
        dismissal = Task {
            try? await Task.sleep(for: .seconds(retry || self.pendingText != nil ? 30 : 5))
            if !Task.isCancelled { cancel() }
        }
    }

    @objc func cancel() {
        dismissal?.cancel()
        transcription?.cancel()
        transcription = nil
        stopCapture()
        pendingClip = nil
        pendingText = nil
        overlay.hide()
        icon("waveform")
    }

    @objc private func discard() {
        pendingText = nil
        overlay.hide()
    }

    @objc private func copyText() {
        guard let pendingText else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(pendingText, forType: .string)
        discard()
    }

    @objc private func quit() { NSApp.terminate(nil) }
    func applicationWillTerminate(_ notification: Notification) { cancel(); workspace.close() }
}
