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
        return try clip.finish()
    }

    deinit {
        engine.stop()
        engine.inputNode.removeTap(onBus: 0)
    }
}

private func storage(_ pointer: UnsafeMutableRawPointer) -> NSMutableData {
    Unmanaged<NSMutableData>.fromOpaque(pointer).takeUnretainedValue()
}

final class Clip: @unchecked Sendable {
    private let data = NSMutableData()
    private let lock = NSLock()
    private var file: AudioFileID?
    private var encoder: ExtAudioFileRef?
    private var volume: CGFloat = 0
    private var duration: TimeInterval = 0
    private var interrupted = false

    var level: CGFloat { lock.withLock { volume } }
    var elapsed: TimeInterval { lock.withLock { duration } }
    var failed: Bool { lock.withLock { interrupted } }

    init(_ input: AVAudioFormat) throws {
        var format = AudioStreamBasicDescription(mSampleRate: 24000, mFormatID: kAudioFormatMPEG4AAC,
            mFormatFlags: 0, mBytesPerPacket: 0, mFramesPerPacket: 1024, mBytesPerFrame: 0,
            mChannelsPerFrame: 1, mBitsPerChannel: 0, mReserved: 0)
        let status = AudioFileInitializeWithCallbacks(Unmanaged.passUnretained(data).toOpaque(), {
            context, offset, count, buffer, read in
            let bytes = storage(context)
            let size = min(Int(count), max(0, bytes.length - Int(offset)))
            if size > 0 { bytes.getBytes(buffer, range: NSRange(location: Int(offset), length: size)) }
            read.pointee = UInt32(size)
            return noErr
        }, { context, offset, count, buffer, written in
            let bytes = storage(context)
            let end = Int(offset) + Int(count)
            if end > bytes.length { bytes.length = end }
            bytes.mutableBytes.advanced(by: Int(offset)).copyMemory(from: buffer, byteCount: Int(count))
            written.pointee = count
            return noErr
        }, { Int64(storage($0).length) }, { context, size in
            storage(context).length = Int(size)
            return noErr
        }, kAudioFileM4AType, &format, [], &file)
        guard status == noErr, let file,
              ExtAudioFileWrapAudioFileID(file, true, &encoder) == noErr, let encoder,
              ExtAudioFileSetProperty(encoder, kExtAudioFileProperty_ClientDataFormat,
                                      UInt32(MemoryLayout<AudioStreamBasicDescription>.size), input.streamDescription) == noErr
        else { throw VoiceError.microphone }
    }

    func append(_ buffer: AVAudioPCMBuffer) {
        let frames = Int(buffer.frameLength)
        guard frames > 0, let channel = buffer.floatChannelData?[0] else { return }
        let peak = UnsafeBufferPointer(start: channel, count: frames).reduce(Float.zero) { max($0, abs($1)) }
        lock.withLock {
            guard let encoder, !interrupted else { return }
            interrupted = ExtAudioFileWrite(encoder, buffer.frameLength, buffer.audioBufferList) != noErr
            duration += Double(frames) / buffer.format.sampleRate
            volume = sqrt(CGFloat(peak))
        }
    }

    func finish() throws -> Data? {
        try lock.withLock {
            close()
            guard !interrupted else { throw VoiceError.microphone }
            return duration >= 0.3 ? data as Data : nil
        }
    }

    private func close() {
        if let encoder, ExtAudioFileDispose(encoder) != noErr { interrupted = true }
        encoder = nil
        if let file, AudioFileClose(file) != noErr { interrupted = true }
        file = nil
    }

    deinit { close() }
}
