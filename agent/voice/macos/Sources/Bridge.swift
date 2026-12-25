import Foundation

final class Bridge {
    private let process = Process()
    private let input = Pipe()

    func start(offer: String, answer: @escaping (String) -> Void, ended: @escaping () -> Void) throws {
        let resources = Bundle.main.resourceURL!
        let paths = try String(contentsOf: resources.appendingPathComponent("paths"), encoding: .utf8)
        let output = Pipe()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/env")
        process.arguments = ["node", resources.appendingPathComponent("voice/bridge.mjs").path]
        process.environment = ProcessInfo.processInfo.environment.filter {
            ["HOME", "USER", "TMPDIR", "LANG", "CODEX_HOME", "LOGNAME"].contains($0.key)
        }
        process.environment?["PATH"] = paths
        process.standardInput = input
        process.standardOutput = output
        process.standardError = FileHandle.nullDevice
        process.terminationHandler = { _ in DispatchQueue.main.async { ended() } }
        try process.run()
        DispatchQueue.global().async {
            let reader = output.fileHandleForReading
            var data = Data()
            while true {
                let chunk = reader.availableData
                if chunk.isEmpty { break }
                data.append(chunk)
                if data.last == 10 {
                    if let sdp = try? JSONDecoder().decode(String.self, from: data) {
                        DispatchQueue.main.async { answer(sdp) }
                    }
                    break
                }
            }
        }
        var data = try JSONEncoder().encode(offer)
        data.append(10)
        try input.fileHandleForWriting.write(contentsOf: data)
    }

    func stop() {
        try? input.fileHandleForWriting.close()
    }
}
