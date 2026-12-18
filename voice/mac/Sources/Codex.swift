import Foundation

enum VoiceError: LocalizedError {
    case missingCLI, login, unavailable, request(Int), empty, microphone, short

    var errorDescription: String? {
        switch self {
        case .missingCLI: return "Install the Codex CLI"
        case .login: return "Log in from the Voice menu"
        case .unavailable: return "Codex is unavailable"
        case .request(let code): return "Transcription failed (\(code))"
        case .empty: return "No speech detected"
        case .microphone: return "Check microphone access"
        case .short: return "Recording too short"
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

    private static func authorization(refresh: Bool) throws -> String {
        let task = try process(["app-server", "--listen", "stdio://"])
        let input = Pipe(), output = Pipe()
        task.standardInput = input
        task.standardOutput = output
        try task.run()
        defer {
            try? input.fileHandleForWriting.close()
            if task.isRunning { task.terminate() }
        }
        DispatchQueue.global().asyncAfter(deadline: .now() + 15) {
            if task.isRunning { task.terminate() }
        }
        func send(_ object: [String: Any]) throws {
            var data = try JSONSerialization.data(withJSONObject: object)
            data.append(10)
            try input.fileHandleForWriting.write(contentsOf: data)
        }
        var buffer = Data()
        func receive(_ id: Int) throws -> [String: Any] {
            while true {
                if let newline = buffer.firstIndex(of: 10) {
                    let line = buffer[..<newline]
                    buffer.removeSubrange(...newline)
                    guard let message = try JSONSerialization.jsonObject(with: line) as? [String: Any],
                          message["id"] as? Int == id else { continue }
                    guard let result = message["result"] as? [String: Any] else { throw VoiceError.unavailable }
                    return result
                }
                let bytes = output.fileHandleForReading.availableData
                guard !bytes.isEmpty, buffer.count < 4_000_000 else { throw VoiceError.unavailable }
                buffer.append(bytes)
            }
        }
        let version = Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
        try send(["id": 1, "method": "initialize", "params": [
            "clientInfo": ["name": "voice_mac", "title": "Voice", "version": version]]])
        _ = try receive(1)
        try send(["method": "initialized"])
        try send(["id": 2, "method": "getAuthStatus",
                  "params": ["includeToken": true, "refreshToken": refresh]])
        let status = try receive(2)
        guard status["authMethod"] as? String == "chatgpt",
              let token = status["authToken"] as? String, !token.isEmpty else { throw VoiceError.login }
        return token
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
            let token = try authorization(refresh: refresh)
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
            let text = try JSONDecoder().decode(Result.self, from: data).text.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !text.isEmpty else { throw VoiceError.empty }
            return text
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
