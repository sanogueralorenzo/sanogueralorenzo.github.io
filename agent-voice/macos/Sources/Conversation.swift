import AppKit
import WebRTC

final class Conversation: NSObject, RTCPeerConnectionDelegate {
    var onEnd: (() -> Void)?
    private let status = AudioStatus()
    private let bridge = Bridge()
    private var factory: RTCPeerConnectionFactory?
    private var peer: RTCPeerConnection?
    private var channel: RTCDataChannel?
    private var timeout: Timer?

    func start() {
        let factory = RTCPeerConnectionFactory()
        self.factory = factory
        let config = RTCConfiguration()
        config.sdpSemantics = .unifiedPlan
        let constraints = RTCMediaConstraints(mandatoryConstraints: nil, optionalConstraints: nil)
        guard let peer = factory.peerConnection(with: config, constraints: constraints, delegate: self) else {
            return stop()
        }
        self.peer = peer
        let track = factory.audioTrack(withTrackId: "microphone")
        channel = peer.dataChannel(forLabel: "oai-events", configuration: RTCDataChannelConfiguration())
        guard channel != nil, peer.add(track, streamIds: ["voice"]) != nil else { return stop() }

        status.onReady = { [weak self] in
            self?.timeout?.invalidate()
            NSSound(named: "Tink")?.play()
        }
        status.onClose = { [weak self] in self?.stop() }
        channel?.delegate = status
        status.observe(peer)
        timeout = Timer.scheduledTimer(withTimeInterval: 30, repeats: false) { [weak self] _ in self?.stop() }
        Task { @MainActor [weak self] in
            do {
                let offer = try await peer.offer(for: constraints)
                try await peer.setLocalDescription(offer)
                guard let self, self.peer != nil else { return }
                try self.bridge.start(offer: offer.sdp, answer: { [weak self] sdp in
                    self?.accept(sdp)
                }, ended: { [weak self] in self?.stop() })
            } catch {
                self?.stop()
            }
        }
    }

    private func accept(_ sdp: String) {
        peer?.setRemoteDescription(RTCSessionDescription(type: .answer, sdp: sdp)) { [weak self] error in
            if error != nil { DispatchQueue.main.async { self?.stop() } }
        }
    }

    func stop() {
        status.stop()
        timeout?.invalidate()
        peer?.delegate = nil
        channel?.delegate = nil
        channel?.close()
        channel = nil
        peer?.close()
        peer = nil
        factory = nil
        bridge.stop()
        onEnd?()
        onEnd = nil
    }

    func peerConnection(_ peerConnection: RTCPeerConnection, didChange newState: RTCPeerConnectionState) {
        DispatchQueue.main.async { [weak self] in
            switch newState {
            case .disconnected, .failed, .closed: self?.stop()
            default: break
            }
        }
    }

    func peerConnection(_ peerConnection: RTCPeerConnection, didChange stateChanged: RTCSignalingState) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didChange newState: RTCIceConnectionState) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didChange newState: RTCIceGatheringState) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didGenerate candidate: RTCIceCandidate) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didRemove candidates: [RTCIceCandidate]) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didAdd stream: RTCMediaStream) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didRemove stream: RTCMediaStream) {}
    func peerConnectionShouldNegotiate(_ peerConnection: RTCPeerConnection) {}
    func peerConnection(_ peerConnection: RTCPeerConnection, didOpen dataChannel: RTCDataChannel) {}
}
