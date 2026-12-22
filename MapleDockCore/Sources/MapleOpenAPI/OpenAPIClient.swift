import Foundation
import Synchronization

/// NEXON Open API 호출. 응답 원본을 그대로 돌려주고, 해석은 `Endpoint.decode` 가 한다.
///
/// 재시도하지 않는다. 다시 부를지는 오류 종류를 보고 호출한 쪽이 정한다.
public final class OpenAPIClient: Sendable {
    private static let baseURL = URL(string: "https://open.api.nexon.com/maplestory/v1/")!

    private let apiKey: APIKey
    private let limiter: CallLimiter
    private let transport: any HTTPTransport
    private let isRevoked = Atomic(false)

    public convenience init(apiKey: APIKey, limiter: CallLimiter) {
        self.init(apiKey: apiKey, limiter: limiter, transport: URLSessionTransport())
    }

    init(apiKey: APIKey, limiter: CallLimiter, transport: any HTTPTransport) {
        self.apiKey = apiKey
        self.limiter = limiter
        self.transport = transport
    }

    /// 키를 지우거나 바꾼 뒤에 부른다. 진행 중이던 수집도 다음 호출에서 멈추고, 이미 보낸 요청의 응답은 버린다.
    public func revoke() { isRevoked.store(true, ordering: .relaxed) }

    private func checkRevoked() throws {
        if isRevoked.load(ordering: .relaxed) { throw OpenAPIError.keyRevoked }
    }

    public func data<Response>(for endpoint: Endpoint<Response>, priority: CallPriority = .userInitiated) async throws -> Data {
        try checkRevoked()
        try await limiter.acquire(priority)
        try checkRevoked()
        let (data, response) = try await send(request(for: endpoint))
        try checkRevoked()
        guard response.statusCode == 200 else {
            throw OpenAPIError(status: response.statusCode, body: data)
        }
        // 모든 응답은 JSON 객체다. 점검 안내 같은 것이 기록으로 저장되면 그날을 다시 받지 않게 된다.
        guard (try? JSONSerialization.jsonObject(with: data)) is [String: Any] else { throw OpenAPIError.malformedResponse }
        return data
    }

    private func request<Response>(for endpoint: Endpoint<Response>) -> URLRequest {
        var url = Self.baseURL.appending(path: endpoint.path)
        if !endpoint.query.isEmpty { url.append(queryItems: endpoint.query) }
        var request = URLRequest(url: url)
        request.setValue(apiKey.value, forHTTPHeaderField: "x-nxopen-api-key")
        request.setValue("application/json", forHTTPHeaderField: "accept")
        return request
    }

    private func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        do {
            return try await transport.send(request)
        } catch let error as URLError {
            if error.code == .cancelled { throw CancellationError() }
            throw OpenAPIError.network(error.code)
        }
    }
}
