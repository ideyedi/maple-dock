import Foundation
import MapleDockCore

/// `/usr/bin/security` 를 거쳐 로그인 키체인에 키를 둔다.
///
/// 팀 ID 없이 서명한 앱이 Keychain API 를 직접 쓰면 다시 빌드할 때마다 키체인이 다른 앱으로 본다.
/// 항목을 만들고 읽는 주체를 `security` 로 고정해 이 문제를 피한다.
nonisolated struct SecurityToolKeyStore: APIKeyStore {
    enum Failure: Error, Equatable {
        case timedOut
        case commandFailed(status: Int32, message: String)
    }

    private static let service = "com.ideyedi.MapleDock.openapi"
    private static let account = "nexon-open-api"
    private static let item = ["-s", service, "-a", account]
    private static let itemNotFound: Int32 = 44

    func save(_ key: APIKey) async throws {
        // 인자로 넘기면 다른 프로세스가 ps 로 볼 수 있어 표준 입력으로 명령을 보낸다.
        let hex = key.value.utf8.map { String(format: "%02x", $0) }.joined()
        let result = try await run(
            ["-i"],
            input: "add-generic-password -U \(Self.item.joined(separator: " ")) -X \(hex)\n"
        )
        try check(result)
    }

    func load() async throws -> APIKey? {
        let result = try await run(["find-generic-password"] + Self.item + ["-w"])
        if result.status == Self.itemNotFound { return nil }
        try check(result)
        return APIKey(result.output)
    }

    func delete() async throws {
        let result = try await run(["delete-generic-password"] + Self.item)
        if result.status == Self.itemNotFound { return }
        try check(result)
    }

    private struct Result {
        var status: Int32
        var output: String
        var error: String
        var timedOut: Bool
    }

    private func check(_ result: Result) throws {
        if result.timedOut { throw Failure.timedOut }
        guard result.status == 0 else {
            throw Failure.commandFailed(status: result.status, message: result.error)
        }
    }

    /// 키체인 창이 뜨면 `security` 가 응답을 기다리며 멈추므로 제한 시간을 둔다.
    private func run(_ arguments: [String], input: String? = nil, timeout: TimeInterval = 10) async throws -> Result {
        try await withCheckedThrowingContinuation { continuation in
            DispatchQueue.global(qos: .userInitiated).async {
                continuation.resume(with: Swift.Result {
                    try Self.runBlocking(arguments, input: input, timeout: timeout)
                })
            }
        }
    }

    private static func runBlocking(_ arguments: [String], input: String?, timeout: TimeInterval) throws -> Result {
        let process = Process()
        process.executableURL = URL(filePath: "/usr/bin/security")
        process.arguments = arguments
        let stdin = Pipe(), stdout = Pipe(), stderr = Pipe()
        process.standardInput = stdin
        process.standardOutput = stdout
        process.standardError = stderr
        let finished = DispatchSemaphore(value: 0)
        process.terminationHandler = { _ in finished.signal() }

        try process.run()
        if let input { try stdin.fileHandleForWriting.write(contentsOf: Data(input.utf8)) }
        try stdin.fileHandleForWriting.close()

        // 출력은 키 한 줄이나 짧은 오류라 파이프 버퍼를 넘지 않는다.
        let timedOut = finished.wait(timeout: .now() + timeout) == .timedOut
        if timedOut {
            process.terminate()
            finished.wait()
        }
        let output = try stdout.fileHandleForReading.readToEnd() ?? Data()
        let error = try stderr.fileHandleForReading.readToEnd() ?? Data()
        return Result(
            status: process.terminationStatus,
            output: String(decoding: output, as: UTF8.self),
            error: String(decoding: error, as: UTF8.self),
            timedOut: timedOut
        )
    }
}
