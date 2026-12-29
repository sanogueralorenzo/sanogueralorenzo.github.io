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
        if !trusted { notice("Allow Accessibility in the Voice menu", warning: false) }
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
        item.button?.toolTip = "Fn to start or finish · Fn + Control to finish and shorten"
    }

    private func add(_ title: String, _ action: Selector? = nil, key: String = "") {
        let entry = menu.addItem(withTitle: title, action: action, keyEquivalent: key)
        entry.target = self
    }

    private func addShortcut(_ name: String, keys: String) {
        let title = NSTextField(labelWithString: name)
        title.font = .systemFont(ofSize: 13, weight: .medium)
        let shortcut = NSTextField(labelWithString: keys)
        shortcut.font = .systemFont(ofSize: 13)
        shortcut.textColor = .tertiaryLabelColor
        let header = NSStackView(views: [title, NSView(), shortcut])
        header.orientation = .horizontal
        header.alignment = .centerY
        header.edgeInsets = NSEdgeInsets(top: 6, left: 10, bottom: 4, right: 10)
        header.frame = NSRect(x: 0, y: 0, width: 240, height: 28)
        header.autoresizingMask = .width
        let row = NSMenuItem()
        row.view = header
        menu.addItem(row)
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        if recorder != nil {
            add("Finish dictation", #selector(finishDictation))
            add("Finish and shorten", #selector(finishAndShorten))
        } else if loggingIn {
            add("Waiting for browser login…")
        } else if authenticated == true {
            addShortcut("Start or finish", keys: "Fn")
            addShortcut("Finish and shorten", keys: "Fn + Control")
        } else if let authError {
            add(authError)
            add("Check again", #selector(refreshAccount))
        } else if authenticated == false {
            add("Log in", #selector(login))
        } else {
            add("Checking Codex…")
        }
        if recorder != nil || transcription != nil || pendingClip != nil {
            add("Cancel", #selector(cancel))
        } else if authenticated == true {
            if !trusted { add("Allow Accessibility…", #selector(access)) }
            if AVCaptureDevice.authorizationStatus(for: .audio) != .authorized {
                add("Allow Microphone…", #selector(microphone))
            }
            if chatGPTOpen { add("Fn paused while ChatGPT is open") }
        }
        if pendingText != nil {
            add("Copy last dictation", #selector(copyText))
            add("Discard dictation", #selector(discard))
        }
        menu.addItem(.separator())
        add("Quit", #selector(quit), key: "q")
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

    private func toggle(_ mode: DictationMode) {
        guard transcription == nil else { return }
        if recorder != nil { finish(mode); return }
        guard mode == .regular, !chatGPTOpen, !loggingIn else { return }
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
        guard Insertion()?.secure == false else { notice("Private field · dictation paused"); return }
        do {
            recorder = try Recording()
            overlay.listen()
            icon("record.circle.fill")
            let tick = Timer(timeInterval: 1.0 / 30, repeats: true) { [weak self] _ in
                Task { @MainActor in
                    guard let self, let recorder = self.recorder else { return }
                    if !recorder.active { self.notice("Recording interrupted"); return }
                    if recorder.elapsed >= 600 { self.finish(.regular); return }
                    self.overlay.update(recorder.level)
                }
            }
            timer = tick
            RunLoop.main.add(tick, forMode: .common)
        } catch { notice(error.localizedDescription) }
    }

    @objc private func finishDictation() { finish(.regular) }
    @objc private func finishAndShorten() { finish(.ramble) }

    private func finish(_ mode: DictationMode) {
        guard let recording = recorder else { return }
        stopCapture()
        do {
            guard let clip = try recording.finish() else { cancel(); return }
            pendingClip = (clip, mode)
            send()
        } catch { notice(error.localizedDescription) }
    }

    private func stopCapture() {
        timer?.invalidate()
        timer = nil
        recorder = nil
    }

    private func send(retrying: Bool = false) {
        guard let (audio, mode) = pendingClip, transcription == nil else { return }
        dismissal?.cancel()
        let target = Insertion()
        overlay.wait()
        icon("ellipsis.circle")
        transcription = Task {
            do {
                let transcript = try await Codex.transcribe(audio)
                guard !Task.isCancelled else { return }
                guard !transcript.isEmpty else {
                    if retrying { notice("No transcript was returned") } else { cancel() }
                    return
                }
                let rewrite: String?
                if mode == .ramble {
                    overlay.wait(shortening: true)
                    rewrite = try? await Codex.shorten(transcript)
                    guard !Task.isCancelled else { return }
                } else {
                    rewrite = nil
                }
                let text = rewrite ?? transcript
                overlay.hide()
                let inserted = await target?.insert(text) == true
                guard !Task.isCancelled else { return }
                cancel()
                if !inserted {
                    pendingText = text
                    notice("Couldn’t paste · Copy text", warning: false)
                } else if mode == .ramble && rewrite == nil {
                    notice("Couldn’t shorten · Pasted original", warning: false)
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

    @objc private func cancel() {
        dismissal?.cancel()
        transcription?.cancel()
        transcription = nil
        stopCapture()
        pendingClip = nil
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
    func applicationWillTerminate(_ notification: Notification) { cancel() }
}
