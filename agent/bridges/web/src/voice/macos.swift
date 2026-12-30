import AVFoundation
import Foundation
import WebRTC

final class Call: NSObject, RTCPeerConnectionDelegate, RTCDataChannelDelegate {
    private let factory = RTCPeerConnectionFactory()
    private var peer: RTCPeerConnection?
    private var channel: RTCDataChannel?

    func start() async throws {
        guard await AVCaptureDevice.requestAccess(for: .audio) else {
            FileHandle.standardError.write(Data("Allow microphone access in System Settings.\n".utf8))
            exit(1)
        }
        let config = RTCConfiguration()
        config.sdpSemantics = .unifiedPlan
        let constraints = RTCMediaConstraints(mandatoryConstraints: nil, optionalConstraints: nil)
        guard let peer = factory.peerConnection(with: config, constraints: constraints, delegate: self),
              let channel = peer.dataChannel(forLabel: "oai-events", configuration: RTCDataChannelConfiguration()),
              peer.add(factory.audioTrack(withTrackId: "microphone"), streamIds: ["voice"]) != nil
        else { exit(1) }
        self.peer = peer
        self.channel = channel
        channel.delegate = self
        let offer = try await peer.offer(for: constraints)
        try await peer.setLocalDescription(offer)
        try FileHandle.standardOutput.write(contentsOf: JSONEncoder().encode(offer.sdp) + Data([10]))
        guard let line = readLine() else { exit(1) }
        let sdp = try JSONDecoder().decode(String.self, from: Data(line.utf8))
        try await peer.setRemoteDescription(RTCSessionDescription(type: .answer, sdp: sdp))
        _ = readLine()
        exit(0)
    }

    func dataChannelDidChangeState(_ channel: RTCDataChannel) {
        if channel.readyState == .open {
            FileHandle.standardOutput.write(Data("ready\n".utf8))
        } else if channel.readyState == .closed {
            exit(0)
        }
    }

    func dataChannel(_ channel: RTCDataChannel, didReceiveMessageWith buffer: RTCDataBuffer) {}

    func peerConnection(_ peer: RTCPeerConnection, didChange state: RTCPeerConnectionState) {
        if state == .failed || state == .disconnected { exit(1) }
    }

    func peerConnection(_ peer: RTCPeerConnection, didChange state: RTCSignalingState) {}
    func peerConnection(_ peer: RTCPeerConnection, didChange state: RTCIceConnectionState) {}
    func peerConnection(_ peer: RTCPeerConnection, didChange state: RTCIceGatheringState) {}
    func peerConnection(_ peer: RTCPeerConnection, didGenerate candidate: RTCIceCandidate) {}
    func peerConnection(_ peer: RTCPeerConnection, didRemove candidates: [RTCIceCandidate]) {}
    func peerConnection(_ peer: RTCPeerConnection, didAdd stream: RTCMediaStream) {}
    func peerConnection(_ peer: RTCPeerConnection, didRemove stream: RTCMediaStream) {}
    func peerConnectionShouldNegotiate(_ peer: RTCPeerConnection) {}
    func peerConnection(_ peer: RTCPeerConnection, didOpen channel: RTCDataChannel) {}
}

RTCInitializeSSL()
let call = Call()
Task.detached {
    do { try await call.start() } catch { exit(1) }
}
dispatchMain()
