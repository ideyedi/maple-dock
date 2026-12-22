import Foundation
import Synchronization
import Testing
@testable import MapleModels
@testable import MapleOpenAPI

struct OpenAPIClientTests {
    private func client(_ transport: StubTransport, perDay: Int = 10) throws -> OpenAPIClient {
        OpenAPIClient(
            apiKey: try #require(APIKey("dummy-key")),
            limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: perDay), usageStore: MemoryUsageStore()),
            transport: transport
        )
    }

    @Test func 주소와_키_헤더() async throws {
        let transport = StubTransport(200, "{}")
        _ = try await client(transport).data(for: .character(.stat, ocid: "abc", on: GameDate("2026-12-21")))
        let request = try #require(transport.requests.withLock { $0.first })
        #expect(request.url?.absoluteString
            == "https://open.api.nexon.com/maplestory/v1/character/stat?ocid=abc&date=2026-12-21")
        #expect(request.value(forHTTPHeaderField: "x-nxopen-api-key") == "dummy-key")
    }

    @Test func 최신_값은_날짜를_넣지_않는다() async throws {
        let transport = StubTransport(200, "{}")
        _ = try await client(transport).data(for: .character(.basic, ocid: "abc"))
        #expect(transport.requests.withLock { $0.first?.url?.query() } == "ocid=abc")
    }

    @Test func 응답_원본을_그대로_돌려준다() async throws {
        let body = #"{"모르는_항목": 1}"#
        let data = try await client(StubTransport(200, body)).data(for: .characterList)
        #expect(String(decoding: data, as: UTF8.self) == body)
    }

    @Test(arguments: [
        (400, "OPENAPI00003", OpenAPIError.invalidIdentifier),
        (400, "OPENAPI00004", .invalidParameter),
        (400, "OPENAPI00005", .invalidKey),
        (429, "OPENAPI00007", .callLimitExceeded),
        (400, "OPENAPI00009", .dataNotReady),
        (400, "OPENAPI00010", .underMaintenance),
        (503, "OPENAPI00011", .underMaintenance),
        (500, "OPENAPI00001", .unexpected(status: 500, code: "OPENAPI00001")),
    ])
    func 오류_코드(status: Int, code: String, expected: OpenAPIError) async throws {
        let client = try client(StubTransport(status, #"{"error":{"name":"\#(code)","message":"-"}}"#))
        await #expect(throws: expected) { try await client.data(for: .characterList) }
    }

    @Test func 폐기한_키로는_부르지_않는다() async throws {
        let transport = StubTransport(200, "{}")
        let client = try client(transport)
        client.revoke()
        await #expect(throws: OpenAPIError.keyRevoked) { try await client.data(for: .characterList) }
        #expect(transport.requests.withLock { $0.isEmpty })
    }

    /// 제한기는 차례를 기다리기 직전에 횟수를 저장한다. 그때 폐기해 기다리던 중에 폐기된 것과 같게 만든다.
    @Test func 차례를_기다리던_요청은_보내지_않는다() async throws {
        let transport = StubTransport(200, "{}")
        let usageStore = NotifyingUsageStore()
        let client = OpenAPIClient(
            apiKey: try #require(APIKey("dummy-key")),
            limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 10), usageStore: usageStore),
            transport: transport
        )
        usageStore.onSave.withLock { $0 = { client.revoke() } }
        await #expect(throws: OpenAPIError.keyRevoked) { try await client.data(for: .characterList) }
        #expect(usageStore.load()?.count == 1)
        #expect(transport.requests.withLock { $0.isEmpty })
    }

    private final class NotifyingUsageStore: CallUsageStore {
        let onSave = Mutex<(@Sendable () -> Void)?>(nil)
        private let store = MemoryUsageStore()
        func load() -> DailyUsage? { store.load() }
        func save(_ usage: DailyUsage) {
            store.save(usage)
            onSave.withLock { $0 }?()
        }
    }

    @Test func 이미_보낸_요청의_응답은_버린다() async throws {
        let gate = Gate()
        let client = OpenAPIClient(
            apiKey: try #require(APIKey("dummy-key")),
            limiter: CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 10), usageStore: MemoryUsageStore()),
            transport: gate
        )
        let call = Task { try await client.data(for: .characterList) }
        while gate.count == 0 { await Task.yield() }
        client.revoke()
        gate.open()
        await #expect(throws: OpenAPIError.keyRevoked) { try await call.value }
        #expect(gate.count == 1)
    }

    /// 열어 줄 때까지 응답을 미루는 가짜 서버.
    private final class Gate: HTTPTransport {
        private let state = Mutex((count: 0, isOpen: false))
        var count: Int { state.withLock(\.count) }
        func open() { state.withLock { $0.isOpen = true } }

        func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
            state.withLock { $0.count += 1 }
            while !state.withLock(\.isOpen) { try await Task.sleep(for: .milliseconds(1)) }
            return (Data("{}".utf8), HTTPURLResponse(url: request.url!, statusCode: 200, httpVersion: nil, headerFields: nil)!)
        }
    }

    @Test func 본문이_없는_오류() async throws {
        let limited = try client(StubTransport(429, ""))
        await #expect(throws: OpenAPIError.callLimitExceeded) { try await limited.data(for: .characterList) }
        let broken = try client(StubTransport(502, "<html>"))
        await #expect(throws: OpenAPIError.unexpected(status: 502, code: nil)) {
            try await broken.data(for: .characterList)
        }
    }

    @Test func 네트워크_오류에_주소를_싣지_않는다() async throws {
        let failure = URLError(.timedOut, userInfo: [NSURLErrorFailingURLErrorKey: URL(string: "https://host/?ocid=secret")!])
        let client = try client(StubTransport(failure))
        let error = await #expect(throws: OpenAPIError.self) { try await client.data(for: .character(.basic, ocid: "secret")) }
        #expect(error == .network(.timedOut))
        #expect(!String(reflecting: error).contains("secret"))
    }

    @Test func 취소는_취소로_알린다() async throws {
        let client = try client(StubTransport(URLError(.cancelled)))
        await #expect(throws: CancellationError.self) { try await client.data(for: .characterList) }
    }

    @Test func 일일_한도를_다_쓰면_보내지_않는다() async throws {
        let transport = StubTransport(200, "{}")
        let client = try client(transport, perDay: 1)
        _ = try await client.data(for: .characterList)
        await #expect(throws: OpenAPIError.dailyLimitReached) { try await client.data(for: .characterList) }
        #expect(transport.requests.withLock(\.count) == 1)
    }
}
