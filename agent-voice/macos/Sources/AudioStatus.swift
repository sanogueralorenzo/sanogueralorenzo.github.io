import AppKit
import OSLog
import WebRTC

final class AudioStatus: NSObject, RTCDataChannelDelegate {
    private let log = Logger(subsystem: "io.github.sanogueralorenzo.agent-voice", category: "call")
    private var timer: Timer?
    private var reported = Set<String>()
    var onReady: (() -> Void)?
    var onClose: (() -> Void)?

    func observe(_ peer: RTCPeerConnection) {
        log.notice("Connecting")
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self, weak peer] _ in
            peer?.statistics { report in
                DispatchQueue.main.async { self?.inspect(report) }
            }
        }
    }

    private func inspect(_ report: RTCStatisticsReport) {
        for stat in report.statistics.values {
            switch stat.type {
            case "media-source":
                if let energy = stat.values["totalAudioEnergy"] as? Double {
                    reportOnce(energy > 0.000001 ? "Microphone signal detected" : "Microphone silent")
                }
            case "outbound-rtp":
                if (stat.values["packetsSent"] as? Int ?? 0) > 0 { reportOnce("Sending audio packets") }
            case "inbound-rtp":
                if (stat.values["totalAudioEnergy"] as? Double ?? 0) > 0.000001 {
                    reportOnce("Received non-silent audio")
                }
            default: break
            }
        }
    }

    private func reportOnce(_ stage: String) {
        if reported.insert(stage).inserted { log.notice("\(stage, privacy: .public)") }
    }

    func stop() {
        timer?.invalidate()
        timer = nil
        onReady = nil
        onClose = nil
        log.notice("Stopped")
    }

    func dataChannelDidChangeState(_ dataChannel: RTCDataChannel) {
        let state = dataChannel.readyState
        DispatchQueue.main.async { [weak self] in
            if state == .open {
                self?.log.notice("Voice channel open")
                self?.onReady?()
            } else if state == .closed {
                self?.onClose?()
            }
        }
    }

    func dataChannel(_ dataChannel: RTCDataChannel, didReceiveMessageWith buffer: RTCDataBuffer) {
        guard let event = try? JSONSerialization.jsonObject(with: buffer.data) as? [String: Any] else { return }
        switch event["type"] as? String {
        case "session.started": log.notice("Service ready")
        case "input_transcript.added": DispatchQueue.main.async { [weak self] in self?.reportOnce("Speech recognized") }
        case "output_transcript.added": DispatchQueue.main.async { [weak self] in self?.reportOnce("Reply generated") }
        case "error": log.error("Realtime service error")
        default: break
        }
    }
}
