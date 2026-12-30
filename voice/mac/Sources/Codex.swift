import Foundation

enum VoiceError: LocalizedError {
    case missingCLI, login, unavailable, request(Int), microphone

    var errorDescription: String? {
        switch self {
        case .missingCLI: return "Install the Codex CLI"
        case .login: return "Log in from the Voice menu"
        case .unavailable: return "Codex is unavailable"
        case .request(let code): return "Transcription failed (\(code))"
        case .microphone: return "Check microphone access"
        }
    }
}

final class Codex: Sendable {
    private let startup = Task { try await Server() }
    private static let session: URLSession = {
        let config = URLSessionConfiguration.ephemeral
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        return URLSession(configuration: config, delegate: NoRedirects(), delegateQueue: nil)
    }()

    deinit { startup.cancel() }

    static var executablePaths: [String] {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return ["/opt/homebrew/bin", "/usr/local/bin", home.path + "/.local/bin",
                home.path + "/.codex/packages/standalone/current/bin", "/usr/bin", "/bin"]
    }

    private static func process(_ arguments: [String]) throws -> Process {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let paths = executablePaths
        guard let executable = paths.map({ $0 + "/codex" }).first(where: FileManager.default.isExecutableFile)
        else { throw VoiceError.missingCLI }
        let task = Process()
        task.executableURL = URL(fileURLWithPath: executable)
        task.currentDirectoryURL = home
        var env = ProcessInfo.processInfo.environment
        env["CODEX_HOME"] = home.appendingPathComponent(".codex").path
        env["PATH"] = paths.joined(separator: ":")
        for key in ["OPENAI_API_KEY", "CODEX_API_KEY", "CODEX_ACCESS_TOKEN"] { env[key] = nil }
        task.environment = env
        task.arguments = arguments
        task.standardError = FileHandle.nullDevice
        task.standardOutput = FileHandle.nullDevice
        task.standardInput = FileHandle.nullDevice
        return task
    }

    static func login() throws {
        let task = try process(["login"])
        try task.run()
        task.waitUntilExit()
        guard task.terminationStatus == 0 else { throw VoiceError.login }
    }

    static func signedIn() throws -> Bool {
        let task = try process(["login", "status"])
        let output = Pipe()
        task.standardError = output
        task.standardOutput = output
        try task.run()
        let data = output.fileHandleForReading.readDataToEndOfFile()
        task.waitUntilExit()
        return task.terminationStatus == 0 && String(decoding: data, as: UTF8.self).contains("ChatGPT")
    }

    actor Server {
        private let task: Process
        private let input = Pipe()
        private let output = Pipe()
        private var buffer = Data()
        private var id = 0

        init() async throws {
            try Task.checkCancellation()
            task = try Codex.process(["app-server", "--listen", "stdio://"])
            task.standardInput = input
            task.standardOutput = output
            try task.run()
            try await timed(until: .now() + 15) {
                let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
                _ = try request("initialize", [
                    "clientInfo": ["name": "voice_mac", "title": "Voice", "version": version],
                    "capabilities": ["experimentalApi": true]
                ])
                try send(["method": "initialized"])
            }
        }

        deinit { close() }

        nonisolated func close() {
            if task.isRunning { task.terminate() }
        }

        func timed<T>(until deadline: DispatchTime, _ work: () throws -> T) async throws -> T {
            let timeout = DispatchSource.makeTimerSource(flags: .strict, queue: .global())
            timeout.setEventHandler { [weak self] in self?.close() }
            timeout.schedule(deadline: deadline)
            timeout.activate()
            defer { timeout.cancel() }
            return try await withTaskCancellationHandler {
                try Task.checkCancellation()
                guard task.isRunning else { throw VoiceError.unavailable }
                return try work()
            } onCancel: { self.close() }
        }

        private func send(_ object: [String: Any]) throws {
            try Task.checkCancellation()
            var data = try JSONSerialization.data(withJSONObject: object)
            data.append(10)
            try input.fileHandleForWriting.write(contentsOf: data)
        }

        func receive() throws -> [String: Any] {
            while true {
                try Task.checkCancellation()
                if let newline = buffer.firstIndex(of: 10) {
                    let line = buffer[..<newline]
                    buffer.removeSubrange(...newline)
                    guard let message = try JSONSerialization.jsonObject(with: line) as? [String: Any]
                    else { throw VoiceError.unavailable }
                    return message
                }
                let bytes = output.fileHandleForReading.availableData
                guard !bytes.isEmpty, buffer.count < 4_000_000 else { throw VoiceError.unavailable }
                buffer.append(bytes)
            }
        }

        func request(_ method: String, _ params: [String: Any]) throws -> [String: Any] {
            id += 1
            try send(["id": id, "method": method, "params": params])
            while true {
                let message = try receive()
                guard message["id"] as? Int == id else { continue }
                guard let result = message["result"] as? [String: Any] else { throw VoiceError.unavailable }
                return result
            }
        }

        func authorization(refresh: Bool) async throws -> String {
            try await timed(until: .now() + 15) {
                let status = try request("getAuthStatus", ["includeToken": true, "refreshToken": refresh])
                guard status["authMethod"] as? String == "chatgpt",
                      let token = status["authToken"] as? String, !token.isEmpty else { throw VoiceError.login }
                return token
            }
        }
    }

    func transcribe(_ audio: Data, shorten: Bool) async throws -> String {
        let server = try await withTaskCancellationHandler {
            try await startup.value
        } onCancel: { startup.cancel() }
        defer { server.close() }
        try Task.checkCancellation()
        let boundary = UUID().uuidString
        var body = Data("--\(boundary)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.m4a\"\r\nContent-Type: audio/mp4\r\n\r\n".utf8)
        body.append(audio)
        body.append(Data("\r\n--\(boundary)--\r\n".utf8))
        for refresh in [false, true] {
            try Task.checkCancellation()
            let token = try await server.authorization(refresh: refresh)
            try Task.checkCancellation()
            var request = URLRequest(url: URL(string: "https://chatgpt.com/backend-api/transcribe")!)
            request.httpMethod = "POST"
            request.timeoutInterval = 45
            request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
            request.setValue("multipart/form-data; boundary=" + boundary, forHTTPHeaderField: "Content-Type")
            request.httpBody = body
            async let preparation = shorten ? (try? await server.prepareRewrite()) : nil
            let (data, response) = try await Self.session.data(for: request)
            let deadline = DispatchTime.now() + 30
            let thread = await preparation
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0
            if code == 401 { continue }
            guard (200..<300).contains(code) else { throw VoiceError.request(code) }
            struct Result: Decodable { let text: String }
            let text = try JSONDecoder().decode(Result.self, from: data).text.trimmingCharacters(in: .whitespacesAndNewlines)
            guard let thread, !text.isEmpty else { return text }
            return (try? await server.shorten(text, thread: thread, deadline: deadline)) ?? text
        }
        throw VoiceError.login
    }
}

private final class NoRedirects: NSObject, URLSessionTaskDelegate {
    func urlSession(_ session: URLSession, task: URLSessionTask,
                    willPerformHTTPRedirection response: HTTPURLResponse, newRequest request: URLRequest,
                    completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}
