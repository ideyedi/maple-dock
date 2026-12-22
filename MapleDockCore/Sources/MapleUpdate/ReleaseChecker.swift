import Foundation

/// GitHub 에서 새 버전을 찾는다. 앱 이름 말고는 아무것도 보내지 않는다.
public struct ReleaseChecker: Sendable {
    typealias Send = @Sendable (URLRequest) async throws -> (Data, URLResponse)

    private let assetName: String
    private let send: Send

    /// `assetName` 파일이 붙은 릴리스만 본다.
    public init(assetName: String) {
        self.init(assetName: assetName) { try await Self.session.data(for: $0) }
    }

    init(assetName: String, send: @escaping Send) {
        self.assetName = assetName
        self.send = send
    }

    /// 맞는 릴리스가 없으면 nil.
    public func latest() async throws -> AppRelease? {
        var request = URLRequest(url: URL(string: "https://api.github.com/repos/ideyedi/maple-dock/releases?per_page=20")!)
        request.setValue("MapleDock", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await send(request)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
        return try JSONDecoder().decode([ReleaseEntry].self, from: data).latest(withAsset: assetName)
    }

    /// 자동 확인은 기기 날짜로 하루 한 번까지 한다.
    public static func isAutomaticCheckDue(last: Date?, now: Date, calendar: Calendar = .current) -> Bool {
        guard let last else { return true }
        return !calendar.isDate(last, inSameDayAs: now)
    }

    private static let session: URLSession = {
        let configuration = URLSessionConfiguration.ephemeral
        configuration.urlCache = nil
        configuration.timeoutIntervalForRequest = 15
        return URLSession(configuration: configuration)
    }()
}
