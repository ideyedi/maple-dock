import Foundation

/// `/usr/bin/security` 를 거쳐 쓰는 로그인 키체인 항목.
///
/// 팀 ID 없이 서명한 앱이 Keychain API 를 직접 쓰면 다시 빌드할 때마다 키체인이 다른 앱으로 본다.
/// 항목을 만들고 읽는 주체를 `security` 로 고정해 이 문제를 피한다.
nonisolated struct KeychainItem: Sendable {
    enum Failure: Error, Equatable {
        case timedOut
        case commandFailed(status: Int32)
    }

    let service: String
    let account: String

    private static let itemNotFound: Int32 = 44

    func save(_ text: String) async throws {
        // 인자로 넘기면 다른 프로세스가 ps 로 볼 수 있어 표준 입력으로 명령을 보낸다.
        let hex = text.utf8.map { String(format: "%02x", $0) }.joined()
        try await Self.run(["-i"], input: "add-generic-password -U -s \(service) -a \(account) -X \(hex)\n")
    }

    /// 없으면 nil.
    func load() async throws -> String? {
        try await Self.run(["find-generic-password", "-s", service, "-a", account, "-w"])
    }

    /// 지운 것이 있으면 true.
    @discardableResult
    func delete() async throws -> Bool {
        try await Self.run(["delete-generic-password", "-s", service, "-a", account]) != nil
    }

    static func deleteAll(service: String) async throws {
        while try await run(["delete-generic-password", "-s", service]) != nil {}
    }

    /// 항목이 없으면 nil. 키체인 창이 뜨면 `security` 가 응답을 기다리며 멈추므로 제한 시간을 둔다.
    @discardableResult
    private static func run(_ arguments: [String], input: String? = nil, timeout: TimeInterval = 10) async throws -> String? {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .userInitiated).async {
                continuation.resume(with: Result { try runBlocking(arguments, input: input, timeout: timeout) })
            }
        }
    }

    private static func runBlocking(_ arguments: [String], input: String?, timeout: TimeInterval) throws -> String? {
        let process = Process()
        process.executableURL = URL(filePath: "/usr/bin/security")
        process.arguments = arguments
        let stdin = Pipe(), stdout = Pipe()
        process.standardInput = stdin
        process.standardOutput = stdout
        process.standardError = FileHandle.nullDevice
        let finished = DispatchSemaphore(value: 0)
        process.terminationHandler = { _ in finished.signal() }

        try process.run()
        if let input { try stdin.fileHandleForWriting.write(contentsOf: Data(input.utf8)) }
        try stdin.fileHandleForWriting.close()

        // 한 항목은 몇 KB 라 출력이 파이프 버퍼를 넘지 않는다.
        guard finished.wait(timeout: .now() + timeout) == .success else {
            process.terminate()
            finished.wait()
            throw Failure.timedOut
        }
        let output = try stdout.fileHandleForReading.readToEnd() ?? Data()
        switch process.terminationStatus {
        case 0: return String(decoding: output, as: UTF8.self)
        case itemNotFound: return nil
        case let status: throw Failure.commandFailed(status: status)
        }
    }
}
