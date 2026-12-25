import AgentRemote
import AVFoundation
import Security
import SwiftUI

@main
struct RemoteApp: App {
    @UIApplicationDelegateAdaptor(DeviceServices.self) var device

    var body: some Scene {
        WindowGroup { RemoteView(device: device).ignoresSafeArea() }
    }
}

struct RemoteView: UIViewControllerRepresentable {
    let device: DeviceServices

    func makeUIViewController(context: Context) -> UIViewController {
        let controller = MainKt.controller(phone: device)
        device.attachments.controller = controller
        return controller
    }
    func updateUIViewController(_ controller: UIViewController, context: Context) {}
}

final class DeviceServices: NSObject, Phone, UIApplicationDelegate {
    let results = Results()
    let attachments = AttachmentPicker()

    func cameraAvailable() -> Bool { UIImagePickerController.isSourceTypeAvailable(.camera) }

    func pick(source: String, done: @escaping (String, String, String) -> Void) {
        DispatchQueue.main.async { self.attachments.pick(source, done: done) }
    }

    func application(_ application: UIApplication, didFinishLaunchingWithOptions options: [UIApplication.LaunchOptionsKey: Any]? = nil) -> Bool {
        results.start(self)
        return true
    }

    func onResult(handler: ((String) -> Void)?) { results.bind(handler) }
    func watch(key: String) { results.watch(key) }
    func view(key: String) { results.view(key) }

    private let query: [String: Any] = [
        kSecClass as String: kSecClassGenericPassword,
        kSecAttrService as String: "com.sanogueralorenzo.agentremote",
        kSecAttrAccount as String: "host"
    ]
    private let audio = FileManager.default.temporaryDirectory.appendingPathComponent("dictation.m4a")
    private var recorder: AVAudioRecorder?

    func load() -> String {
        var result: CFTypeRef?
        var options = query
        options[kSecReturnData as String] = true
        guard SecItemCopyMatching(options as CFDictionary, &result) == errSecSuccess,
              let data = result as? Data else { return "" }
        return String(decoding: data, as: UTF8.self)
    }

    func save(value: String) {
        results.clear()
        SecItemDelete(query as CFDictionary)
        guard !value.isEmpty else { return }
        var item = query
        item[kSecValueData as String] = Data(value.utf8)
        item[kSecAttrAccessible as String] = kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        SecItemAdd(item as CFDictionary, nil)
    }

    func trust(challenge: URLAuthenticationChallenge, certificate: String) -> Bool {
        var base64 = certificate.replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
        while base64.count % 4 != 0 { base64 += "=" }
        guard let trust = challenge.protectionSpace.serverTrust, let bytes = Data(base64Encoded: base64),
              let cert = SecCertificateCreateWithData(nil, bytes as CFData),
              SecTrustSetAnchorCertificates(trust, [cert] as CFArray) == errSecSuccess,
              SecTrustSetAnchorCertificatesOnly(trust, true) == errSecSuccess else { return false }
        return SecTrustEvaluateWithError(trust, nil)
    }

    func record(done: @escaping (KotlinBoolean) -> Void) {
        let session = AVAudioSession.sharedInstance()
        session.requestRecordPermission { allowed in
            DispatchQueue.main.async {
                do {
                    guard allowed else { done(false); return }
                    try session.setCategory(.record)
                    try session.setActive(true)
                    self.recorder = try AVAudioRecorder(url: self.audio, settings: [
                        AVFormatIDKey: kAudioFormatMPEG4AAC,
                        AVNumberOfChannelsKey: 1,
                        AVSampleRateKey: 44100,
                        AVEncoderBitRateKey: 64000
                    ])
                    self.recorder?.isMeteringEnabled = true
                    done(KotlinBoolean(bool: self.recorder?.record() == true))
                } catch { done(false) }
            }
        }
    }

    func level() -> Float {
        guard let recorder else { return 0 }
        recorder.updateMeters()
        return pow(10, recorder.peakPower(forChannel: 0) / 20)
    }

    func finish() -> String {
        recorder?.stop()
        defer { cancel() }
        return (try? Data(contentsOf: audio).base64EncodedString()) ?? ""
    }

    func cancel() {
        recorder?.stop()
        recorder = nil
        try? FileManager.default.removeItem(at: audio)
        try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
    }
}
