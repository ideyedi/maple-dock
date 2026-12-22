import Foundation
import Synchronization
@testable import MapleDockCore

final class StubTransport: HTTPTransport {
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
