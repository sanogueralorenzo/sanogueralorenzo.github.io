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

enum Codex {
    private static func process(_ arguments: [String]) throws -> Process {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let paths = ["/opt/homebrew/bin", "/usr/local/bin", home.path + "/.local/bin",
                     home.path + "/.codex/packages/standalone/current/bin", "/usr/bin", "/bin"]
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

    final class Server {
        let input = Pipe()
        let output = Pipe()
        private var buffer = Data()
        private var id = 0

        func send(_ object: [String: Any]) throws {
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
    }

    static func withServer(timeout: TimeInterval, _ work: (Server) throws -> String) async throws -> String {
        try Task.checkCancellation()
        let task = try process(["app-server", "--listen", "stdio://"])
        let server = Server()
        task.standardInput = server.input
        task.standardOutput = server.output
        try task.run()
        defer {
            try? server.input.fileHandleForWriting.close()
            if task.isRunning { task.terminate() }
        }
        DispatchQueue.global().asyncAfter(deadline: .now() + timeout) {
            if task.isRunning { task.terminate() }
        }
        return try await withTaskCancellationHandler {
            let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
            _ = try server.request("initialize", [
                "clientInfo": ["name": "voice_mac", "title": "Voice", "version": version],
                "capabilities": ["experimentalApi": true]
            ])
            try server.send(["method": "initialized"])
            return try work(server)
        } onCancel: {
            if task.isRunning { task.terminate() }
        }
    }

    private static func authorization(refresh: Bool) async throws -> String {
        try await withServer(timeout: 15) { server in
            let status = try server.request("getAuthStatus", ["includeToken": true, "refreshToken": refresh])
            guard status["authMethod"] as? String == "chatgpt",
                  let token = status["authToken"] as? String, !token.isEmpty else { throw VoiceError.login }
            return token
        }
    }

    static func transcribe(_ audio: Data) async throws -> String {
        let boundary = UUID().uuidString
        var body = Data("--\(boundary)\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.m4a\"\r\nContent-Type: audio/mp4\r\n\r\n".utf8)
        body.append(audio)
        body.append(Data("\r\n--\(boundary)--\r\n".utf8))
        let session = URLSession(configuration: .ephemeral, delegate: NoRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        for refresh in [false, true] {
            try Task.checkCancellation()
            let token = try await authorization(refresh: refresh)
            try Task.checkCancellation()
            var request = URLRequest(url: URL(string: "https://chatgpt.com/backend-api/transcribe")!)
            request.httpMethod = "POST"
            request.timeoutInterval = 45
            request.setValue("Bearer " + token, forHTTPHeaderField: "Authorization")
            request.setValue("multipart/form-data; boundary=" + boundary, forHTTPHeaderField: "Content-Type")
            request.httpBody = body
            let (data, response) = try await session.data(for: request)
            let code = (response as? HTTPURLResponse)?.statusCode ?? 0
            if code == 401 { continue }
            guard (200..<300).contains(code) else { throw VoiceError.request(code) }
            struct Result: Decodable { let text: String }
            return try JSONDecoder().decode(Result.self, from: data).text.trimmingCharacters(in: .whitespacesAndNewlines)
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
