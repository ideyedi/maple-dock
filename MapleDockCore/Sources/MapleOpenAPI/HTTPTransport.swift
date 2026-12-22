import Foundation

protocol HTTPTransport: Sendable {
    func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse)
}

/// 응답이 URL 캐시로 디스크에 남지 않게 하고, 키가 든 헤더가 다른 주소로 넘어가지 않게 리다이렉트를 따라가지 않는다.
struct URLSessionTransport: HTTPTransport {
    private static let session: URLSession = {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 15
        return URLSession(configuration: configuration, delegate: RedirectBlocker(), delegateQueue: nil)
    }()

    func send(_ request: URLRequest) async throws -> (Data, HTTPURLResponse) {
        let (bytes, response) = try await Self.session.bytes(for: request)
        guard let response = response as? HTTPURLResponse else { throw URLError(.badServerResponse) }
        do {
            return (try await Self.collect(bytes, limit: Self.maximumSize), response)
        } catch {
            bytes.task.cancel()
            throw error
        }
    }

    private static let maximumSize = 16 * 1024 * 1024

    /// 압축을 푼 크기로 센다. 미리 알려 준 길이는 압축된 크기이거나 없을 수 있어 믿지 않는다.
    static func collect<Bytes: AsyncSequence>(_ bytes: Bytes, limit: Int) async throws -> Data where Bytes.Element == UInt8 {
        var body: [UInt8] = []
        for try await byte in bytes {
            guard body.count < limit else { throw OpenAPIError.malformedResponse }
            body.append(byte)
        }
        return Data(body)
    }

    private final class RedirectBlocker: NSObject, URLSessionTaskDelegate {
        func urlSession(
            _ session: URLSession,
            task: URLSessionTask,
            willPerformHTTPRedirection response: HTTPURLResponse,
            newRequest request: URLRequest
        ) async -> URLRequest? {
            nil
        }
    }
}
