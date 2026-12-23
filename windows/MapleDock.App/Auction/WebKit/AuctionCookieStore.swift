import Foundation

/// 넥슨 도메인의 세션 쿠키. 웹킷은 만료 시각이 없는 쿠키를 앱을 끌 때 버린다.
nonisolated struct SessionCookie: Codable, Equatable, Sendable {
    let name: String
    let value: String
    let domain: String
    let path: String
    let isSecure: Bool
    let isHTTPOnly: Bool
    let sameSitePolicy: String?

    init?(_ cookie: HTTPCookie) {
        guard cookie.isSessionOnly, Self.isNexon(cookie.domain) else { return nil }
        name = cookie.name
        value = cookie.value
        domain = cookie.domain
        path = cookie.path
        isSecure = cookie.isSecure
        isHTTPOnly = cookie.isHTTPOnly
        sameSitePolicy = cookie.sameSitePolicy?.rawValue
    }

    var httpCookie: HTTPCookie? {
        var properties: [HTTPCookiePropertyKey: Any] = [.name: name, .value: value, .domain: domain, .path: path]
        if isSecure { properties[.secure] = "TRUE" }
        if isHTTPOnly { properties[HTTPCookiePropertyKey("HttpOnly")] = "TRUE" }
        if let sameSitePolicy { properties[.sameSitePolicy] = sameSitePolicy }
        return HTTPCookie(properties: properties)
    }

    private static func isNexon(_ domain: String) -> Bool {
        let domain = domain.lowercased()
        return domain == "nexon.com" || domain.hasSuffix(".nexon.com")
    }
}

/// 넥슨 세션 쿠키를 로그인 키체인에 보관한다.
nonisolated struct AuctionCookieStore: Sendable {
    private struct Saved: Codable {
        var savedAt: Date
        var cookies: [SessionCookie]
    }

    private static let maxAge: TimeInterval = 7 * 24 * 60 * 60
    /// `security -i` 는 한 줄을 4,096바이트까지만 읽는다. 16진수로 두 배가 되고 명령도 들어가므로 나눠 담는다.
    private static let partLength = 1_500

    let service: String

    init(service: String = "com.ideyedi.MapleDock.auction-session") {
        self.service = service
    }

    func save(_ cookies: [SessionCookie], now: Date = .now) async throws {
        guard !cookies.isEmpty else { return try await delete() }
        let text = try JSONEncoder().encode(Saved(savedAt: now, cookies: cookies)).base64EncodedString()
        var rest = text[...]
        var index = 0
        while !rest.isEmpty {
            try await part(index).save(String(rest.prefix(Self.partLength)))
            rest = rest.dropFirst(Self.partLength)
            index += 1
        }
        // 전에 더 길게 보관한 것의 뒷부분.
        while try await part(index).delete() { index += 1 }
    }

    /// 보관한 것이 없거나, 오래됐거나, 저장하다 끊겨 풀리지 않으면 비어 있다.
    func load(now: Date = .now) async throws -> [SessionCookie] {
        var text = ""
        var index = 0
        while let part = try await part(index).load() {
            text += part.trimmingCharacters(in: .newlines)
            index += 1
        }
        guard !text.isEmpty else { return [] }
        guard let data = Data(base64Encoded: text),
              let saved = try? JSONDecoder().decode(Saved.self, from: data),
              now.timeIntervalSince(saved.savedAt) < Self.maxAge
        else {
            try await delete()
            return []
        }
        return saved.cookies
    }

    func delete() async throws { try await KeychainItem.deleteAll(service: service) }

    private func part(_ index: Int) -> KeychainItem {
        KeychainItem(service: service, account: "nexon-session-cookies.\(index)")
    }
}
