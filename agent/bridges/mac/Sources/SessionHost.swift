import Foundation

struct AgentError: LocalizedError {
    let errorDescription: String?
    init(_ message: String) { errorDescription = message }
}

final class SessionHost: @unchecked Sendable {
    private struct Endpoint: Decodable {
        let url: URL
        let token: String
    }
    let http = URLSession(configuration: .ephemeral)
    private let endpoint: Endpoint
    private let process: Process
    private let input: Pipe
    var url: URL { endpoint.url }
    var token: String { endpoint.token }
    var running: Bool { process.isRunning }

    init() throws {
        let task = Process()
        task.executableURL = Bundle.main.bundleURL.appendingPathComponent("Contents/Helpers/agent-host")
        var environment = ProcessInfo.processInfo.environment
        environment["PATH"] = Codex.executablePaths.joined(separator: ":")
        task.environment = environment
        task.currentDirectoryURL = FileManager.default.homeDirectoryForCurrentUser
        let input = Pipe()
        let output = Pipe()
        task.standardInput = input
        task.standardOutput = output
        task.standardError = output
        try task.run()
        let data = output.fileHandleForReading.availableData
        guard let endpoint = try? JSONDecoder().decode(Endpoint.self, from: data) else {
            if task.isRunning { task.terminate() }
            let detail = String(decoding: data, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
            throw AgentError(detail.isEmpty ? "Unable to start Sessions." : detail)
        }
        self.endpoint = endpoint
        self.process = task
        self.input = input
    }

    deinit { try? input.fileHandleForWriting.close() }

    func request(_ path: String) -> URLRequest {
        var request = URLRequest(url: url.appendingPathComponent(path))
        request.httpMethod = "POST"
        request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        return request
    }

    func delegate(_ text: String) async throws -> String {
        var request = request("api")
        request.httpBody = try JSONSerialization.data(withJSONObject: [
            "action": "delegate", "request": UUID().uuidString.lowercased(), "text": text
        ])
        let (data, _) = try await http.data(for: request)
        let result = try JSONSerialization.jsonObject(with: data) as? [String: Any]
        if let message = result?["error"] as? String { throw AgentError(message) }
        guard let session = result?["session"] as? String else {
            throw AgentError("Include a task after the command.")
        }
        return session
    }
}
