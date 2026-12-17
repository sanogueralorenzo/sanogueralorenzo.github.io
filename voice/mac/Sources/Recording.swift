import AVFoundation

final class Recording {
    private let recorder: AVAudioRecorder
    private let directory: URL

    init() throws {
        let directory = FileManager.default.temporaryDirectory.appendingPathComponent("voice-" + UUID().uuidString)
        self.directory = directory
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: false,
                                                attributes: [.posixPermissions: 0o700])
        do {
            recorder = try AVAudioRecorder(url: directory.appendingPathComponent("clip.m4a"), settings: [
                AVFormatIDKey: kAudioFormatMPEG4AAC, AVNumberOfChannelsKey: 1,
                AVSampleRateKey: 24_000, AVEncoderBitRateKey: 64_000
            ])
            recorder.isMeteringEnabled = true
            guard recorder.record() else { throw VoiceError.microphone }
        } catch {
            try? FileManager.default.removeItem(at: directory)
            throw VoiceError.microphone
        }
    }

    var level: CGFloat {
        recorder.updateMeters()
        return CGFloat(min(1, max(0, (recorder.averagePower(forChannel: 0) + 52) / 44)))
    }

    var elapsed: TimeInterval { recorder.currentTime }
    var active: Bool { recorder.isRecording }

    func finish() throws -> Data {
        let duration = recorder.currentTime
        recorder.stop()
        guard duration >= 0.3 else { throw VoiceError.short }
        return try Data(contentsOf: recorder.url)
    }

    deinit {
        recorder.stop()
        try? FileManager.default.removeItem(at: directory)
    }
}
