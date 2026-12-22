import Foundation

/// NEXON Open API 호출. 응답 원본을 그대로 돌려주고, 해석은 `Endpoint.decode` 가 한다.
///
/// 재시도하지 않는다. 다시 부를지는 오류 종류를 보고 호출한 쪽이 정한다.
public final class OpenAPIClient: Sendable {
    private static let baseURL = URL(string: "https://open.api.nexon.com/maplestory/v1/")!

    private let apiKey: APIKey
    private let limiter: CallLimiter
    private let transport: any HTTPTransport

    public convenience init(apiKey: APIKey, limiter: CallLimiter) {
        self.init(apiKey: apiKey, limiter: limiter, transport: URLSessionTransport())
    }

    init(apiKey: APIKey, limiter: CallLimiter, transport: any HTTPTransport) {
        self.apiKey = apiKey
        self.limiter = limiter
        self.transport = transport
    }

    public func data<Response>(for endpoint: Endpoint<Response>, priority: CallPriority = .userInitiated) async throws -> Data {
        try await limiter.acquire(priority)
        let (data, response) = try await send(request(for: endpoint))
        guard response.statusCode == 200 else {
            throw OpenAPIError(status: response.statusCode, body: data)
        }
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
