import AppKit
import AVFoundation

@MainActor
final class Voice: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
    private let overlay = Overlay()
    private let hotkey = Hotkey()
    private let menu = NSMenu()
    private var recorder: Recording?
    private var timer: Timer?
    private var target: Insertion?
    private var audio: Data?
    private var pendingText: String?
    private var transcription: Task<Void, Never>?
    private var dismissal: Task<Void, Never>?
    private var authenticated: Bool?
    private var checking = false
    private var loggingIn = false
    private var authError: String?
    private var trusted = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        menu.delegate = self
        item.menu = menu
        icon("waveform")
        overlay.onDismiss = { [weak self] in self?.cancel() }
        overlay.onRetry = { [weak self] in self?.send() }
        hotkey.toggle = { [weak self] in self?.toggle() }
        hotkey.cancel = { [weak self] in self?.cancel() }
        checkAccess()
        refreshAccount()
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
        let image = NSImage(systemSymbolName: name, accessibilityDescription: "Voice")
        image?.isTemplate = true
        item.button?.image = image
        item.button?.toolTip = "Voice · Tap Fn to dictate"
    }

    private func add(_ title: String, _ action: Selector? = nil, key: String = "") {
        let entry = menu.addItem(withTitle: title, action: action, keyEquivalent: key)
        entry.target = self
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        if loggingIn {
            add("Waiting for browser login…")
        } else if authenticated == true {
            add("Voice · Personal Codex")
        } else if let authError {
            add(authError)
            add("Check again", #selector(refreshAccount))
        } else if authenticated == false {
            add("Log in", #selector(login))
        } else {
            add("Checking Codex…")
        }
        if recorder != nil {
            add("Finish dictation", #selector(toggle))
        }
        if recorder != nil || transcription != nil || audio != nil {
            add("Cancel", #selector(cancel))
        } else if authenticated == true {
            if !trusted { add("Allow Accessibility…", #selector(access)) }
            if AVCaptureDevice.authorizationStatus(for: .audio) != .authorized {
                add("Allow Microphone…", #selector(microphone))
            }
            if chatGPTOpen {
                add("Fn paused while ChatGPT is open")
            } else if trusted {
                add("Tap Fn to start and stop")
            }
        }
        if pendingText != nil {
            add("Copy last dictation", #selector(copyText))
            add("Discard dictation", #selector(discard))
        }
        menu.addItem(.separator())
        add("Quit Voice", #selector(quit), key: "q")
    }

    func menuDidClose(_ menu: NSMenu) {
        if !loggingIn && recorder == nil && transcription == nil { refreshAccount() }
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

    @objc private func login() {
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

    @objc private func access() {
        let options = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true]
        _ = AXIsProcessTrustedWithOptions(options as CFDictionary)
    }

    @objc private func microphone() {
        if AVCaptureDevice.authorizationStatus(for: .audio) == .notDetermined {
            AVCaptureDevice.requestAccess(for: .audio) { _ in }
        } else {
            NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")!)
        }
    }

    @objc private func toggle() {
        guard transcription == nil else { return }
        if recorder != nil { finish(); return }
        guard !chatGPTOpen && !loggingIn else { return }
        cancel()
        guard authenticated == true else {
            refreshAccount()
            notice(authError ?? "Log in from the Voice menu")
            return
        }
        guard AXIsProcessTrusted() else { notice("Allow Accessibility in the Voice menu"); return }
        guard AVCaptureDevice.authorizationStatus(for: .audio) == .authorized else {
            microphone()
            return
        }
        pendingText = nil
        target = Insertion()
        guard target?.secure == false else { notice("Private field · dictation paused"); return }
        do {
            recorder = try Recording()
            overlay.listen()
            icon("record.circle.fill")
            let tick = Timer(timeInterval: 1.0 / 30, repeats: true) { [weak self] _ in
                Task { @MainActor in
                    guard let self, let recorder = self.recorder else { return }
                    if !recorder.active { self.notice("Recording interrupted"); return }
                    if recorder.elapsed >= 600 { self.finish(); return }
                    self.overlay.update(recorder.level)
                }
            }
            timer = tick
            RunLoop.main.add(tick, forMode: .common)
        } catch { notice(error.localizedDescription) }
    }

    private func finish() {
        guard let recording = recorder else { return }
        stopCapture()
        do {
            audio = try recording.finish()
            send()
        } catch { notice(error.localizedDescription) }
    }

    private func stopCapture() {
        timer?.invalidate()
        timer = nil
        recorder = nil
    }

    private func send() {
        guard let audio, transcription == nil else { return }
        dismissal?.cancel()
        overlay.wait()
        icon("ellipsis.circle")
        transcription = Task {
            do {
                let text = try await Codex.transcribe(audio)
                guard !Task.isCancelled else { return }
                let inserted = target?.insert(text) == true
                cancel()
                if !inserted {
                    pendingText = text
                    notice("Copy dictation from the Voice menu", warning: false)
                }
            } catch {
                guard !Task.isCancelled else { return }
                transcription = nil
                if case VoiceError.login = error {
                    authenticated = false
                    notice(error.localizedDescription)
                } else if case VoiceError.empty = error {
                    notice(error.localizedDescription)
                } else {
                    notice(error.localizedDescription, retry: true)
                }
            }
        }
    }

    private func notice(_ text: String, retry: Bool = false, warning: Bool = true) {
        stopCapture()
        if !retry { audio = nil; target = nil }
        dismissal?.cancel()
        icon("waveform")
        overlay.show(text, canRetry: retry, warning: warning)
        dismissal = Task {
            try? await Task.sleep(for: .seconds(retry ? 30 : 5))
            if !Task.isCancelled { cancel() }
        }
    }

    @objc private func cancel() {
        dismissal?.cancel()
        transcription?.cancel()
        transcription = nil
        stopCapture()
        audio = nil
        target = nil
        overlay.hide()
        icon("waveform")
    }

    @objc private func discard() { pendingText = nil }

    @objc private func copyText() {
        guard let pendingText else { return }
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(pendingText, forType: .string)
        self.pendingText = nil
    }

    @objc private func quit() { NSApp.terminate(nil) }
    func applicationWillTerminate(_ notification: Notification) { cancel() }
}
