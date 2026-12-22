import Foundation
import Synchronization
import Testing
@testable import MapleDockCore

private final class StubTransport: HTTPTransport {
    let requests = Mutex<[URLRequest]>([])
    private let result: Result<(Int, String), URLError>

    init(_ status: Int, _ body: String) { result = .success((status, body)) }
    init(_ error: URLError) { result = .failure(error) }

    func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        requests.withLock { $0.append(request) }
        let (status, body) = try result.get()
        let response = HTTPURLResponse(url: request.url!, statusCode: status, httpVersion: nil, headerFields: nil)!
        return (Data(body.utf8), response)
    }
}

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
        _ = try await client(transport).data(for: .stat(ocid: "abc", on: GameDate("2026-12-21")))
        let request = try #require(transport.requests.withLock { $0.first })
        #expect(request.url?.absoluteString
            == "https://open.api.nexon.com/maplestory/v1/character/stat?ocid=abc&date=2026-12-21")
        #expect(request.value(forHTTPHeaderField: "x-nxopen-api-key") == "dummy-key")
    }

    @Test func 최신_값은_날짜를_넣지_않는다() async throws {
        let transport = StubTransport(200, "{}")
        _ = try await client(transport).data(for: .basic(ocid: "abc"))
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
        let error = await #expect(throws: OpenAPIError.self) { try await client.data(for: .basic(ocid: "secret")) }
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
