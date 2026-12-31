import AVFoundation

final class Recording {
    private let engine = AVAudioEngine()
    private let clip: Clip

    init() throws {
        let input = engine.inputNode
        let format = input.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else { throw VoiceError.microphone }
        clip = try Clip(format)
        input.installTap(onBus: 0, bufferSize: 2048, format: format) { [clip] buffer, _ in
            clip.append(buffer)
        }
        try engine.start()
    }

    var level: CGFloat { clip.level }
    var elapsed: TimeInterval { clip.elapsed }
    var active: Bool { engine.isRunning && !clip.failed }

    func finish() throws -> Data? {
        engine.stop()
        guard !clip.failed else { throw VoiceError.microphone }
        return elapsed >= 0.3 ? clip.wave() : nil
    }

    deinit {
        engine.stop()
        engine.inputNode.removeTap(onBus: 0)
    }
}

private final class Clip: @unchecked Sendable {
    private let converter: AVAudioConverter
    private let lock = NSLock()
    private var samples = Data()
    private var volume: CGFloat = 0
    private var interrupted = false
    var level: CGFloat { lock.withLock { volume } }
    var elapsed: TimeInterval { lock.withLock { Double(samples.count) / 32000 } }
    var failed: Bool { lock.withLock { interrupted } }

    init(_ input: AVAudioFormat) throws {
        guard let output = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: 16000,
                                         channels: 1, interleaved: true),
              let converter = AVAudioConverter(from: input, to: output) else { throw VoiceError.microphone }
        self.converter = converter
    }

    func append(_ buffer: AVAudioPCMBuffer) {
        let format = converter.outputFormat
        let count = ceil(Double(buffer.frameLength) * format.sampleRate / buffer.format.sampleRate)
        guard let output = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(count) + 64),
              let channel = output.int16ChannelData?[0] else {
            lock.withLock { interrupted = true }
            return
        }
        var supplied = false
        let status = converter.convert(to: output, error: nil) { _, state in
            state.pointee = supplied ? .noDataNow : .haveData
            if supplied { return nil }
            supplied = true
            return buffer
        }
        let frames = UnsafeBufferPointer(start: channel, count: Int(output.frameLength))
        let peak = frames.reduce(0) { max($0, $1.magnitude) }
        lock.withLock {
            if status == .error { interrupted = true }
            samples.append(frames)
            volume = sqrt(CGFloat(peak) / 32768)
        }
    }

    func wave() -> Data {
        lock.withLock {
            var data = Data("RIFF".utf8)
            func write<T: FixedWidthInteger>(_ value: T) {
                withUnsafeBytes(of: value.littleEndian) { data.append(contentsOf: $0) }
            }
            write(UInt32(36 + samples.count))
            data.append(contentsOf: "WAVEfmt ".utf8)
            write(UInt32(16))
            write(UInt16(1))
            write(UInt16(1))
            write(UInt32(16000))
            write(UInt32(32000))
            write(UInt16(2))
            write(UInt16(16))
            data.append(contentsOf: "data".utf8)
            write(UInt32(samples.count))
            data.append(samples)
            return data
        }
    }
}
