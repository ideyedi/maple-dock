import Foundation
import Synchronization
import WebKit

/// 키체인 대신 메모리에 담고, 시키면 실패한다. 앱의 `KeychainItem` 자리에 들어간다.
nonisolated struct KeychainItem: Sendable {
    struct Failure: Error {}
    struct State {
        var items: [String: String] = [:]
        var failsLoad = false
        var failsDelete = false
    }

    static let state = Mutex(State())

    let service: String
    let account: String

    func save(_ text: String) async throws { Self.state.withLock { $0.items[account] = text } }

    func load() async throws -> String? {
        try Self.state.withLock {
            if $0.failsLoad { throw Failure() }
            return $0.items[account]
        }
    }

    @discardableResult
    func delete() async throws -> Bool {
        try Self.state.withLock {
            if $0.failsDelete { throw Failure() }
            return $0.items.removeValue(forKey: account) != nil
        }
    }

    static func deleteAll(service: String) async throws {
        try state.withLock {
            if $0.failsDelete { throw Failure() }
            $0.items = [:]
        }
    }
}

/// 아무것도 적지 않아 늘 처음 켠 것과 같다.
nonisolated final class EmptyDefaults: UserDefaults {
    override func object(forKey defaultName: String) -> Any? { nil }
    override func set(_ value: Bool, forKey defaultName: String) {}
}

/// 받은 이름의 시험 하나를 돌린다. 웹뷰와 `AuctionSession` 은 메인 런 루프가 돌아야 움직여 xunit 안에서 부르지 못한다.
@main
enum AuctionSessionCases {
    // 아무도 듣지 않는 자리. 낮은 번호는 웹킷이 연결해 보지 않고 막는다.
    private static let unreachable = URL(string: "https://127.0.0.1:59999/")!
    private static let blank = URL(string: "about:blank")!
    private static let store = AuctionCookieStore(service: "fake")

    static func main() async throws {
        switch CommandLine.arguments.last {
        case "unread": try await unread()
        case "leftover": try await leftover()
        case "unreachable": try await unreachablePage()
        case let name: fail("모르는 시험: \(name ?? "")")
        }
    }

    /// 켤 때 읽지 못하면 보관한 것을 그대로 두고, 유지를 껐다 켜면 다시 보관한다.
    private static func unread() async throws {
        try await store.save([cookie("old")])
        KeychainItem.state.withLock { $0.failsLoad = true }
        let session = makeSession(home: blank)
        let cookies = session.webView.configuration.websiteDataStore.httpCookieStore
        try await Task.sleep(for: .seconds(1))
        KeychainItem.state.withLock { $0.failsLoad = false }
        session.webView.reload()
        await cookies.setCookie(cookie("new").httpCookie!)
        try await Task.sleep(for: .seconds(1))
        expect(try await store.load().map(\.value) == ["old"], "읽지 못한 로그인을 덮었다")

        session.keepsLogin = false
        try await until("끄면 지운다") { KeychainItem.state.withLock { $0.items.isEmpty } }
        session.keepsLogin = true
        try await until("다시 켜면 지금 로그인을 보관한다") {
            // 창이 없는 웹뷰는 일이 없으면 웹킷이 재워 쿠키를 한참 뒤에 돌려준다.
            session.webView.reload()
            return try await store.load().map(\.value) == ["new"]
        }
    }

    /// 끄면서 지우지 못하면 알리고, 지우면 거둔다.
    private static func leftover() async throws {
        try await store.save([cookie("old")])
        let session = makeSession(home: blank)
        KeychainItem.state.withLock { $0.failsDelete = true }
        session.keepsLogin = false
        try await until("지우지 못했다고 알린다") { session.hasLeftover }
        KeychainItem.state.withLock { $0.failsDelete = false }
        try await session.clearLogin()
        expect(!session.hasLeftover, "지웠는데 남았다고 알린다")
    }

    /// 보일 페이지가 없을 때만 연결하지 못했다고 알리고, 페이지가 열리면 거둔다.
    private static func unreachablePage() async throws {
        let session = makeSession(home: unreachable)
        _ = session.webView
        try await until("연결하지 못했다고 알린다") { session.isUnreachable }
        // 다시 받기도 첫 페이지를 연다.
        session.reload()
        expect(session.webView.isLoading, "다시 받지 않는다")
        session.webView.loadHTMLString("", baseURL: URL(string: "https://auction.example/")!)
        try await until("페이지가 열리면 거둔다") { !session.isUnreachable && session.host == "auction.example" }

        session.webView.load(URLRequest(url: unreachable))
        try await until("실패할 때까지 기다린다") { !session.webView.isLoading }
        try await Task.sleep(for: .milliseconds(300))
        expect(!session.isUnreachable && session.host == "auction.example", "보던 페이지가 있는데 안내로 가린다")
    }

    private static func makeSession(home: URL) -> AuctionSession {
        AuctionSession(home: home, cookieStore: store, siteData: .nonPersistent(), defaults: EmptyDefaults())
    }

    private static func cookie(_ value: String) -> SessionCookie {
        SessionCookie(HTTPCookie(properties: [.name: "dummy", .value: value, .domain: ".nexon.com", .path: "/"])!)!
    }

    private static func until(_ what: String, _ condition: () async throws -> Bool) async throws {
        for _ in 0..<300 {
            if try await condition() { return }
            try await Task.sleep(for: .milliseconds(100))
        }
        fail(what)
    }

    private static func expect(_ condition: Bool, _ what: String) { if !condition { fail(what) } }

    private static func fail(_ what: String) -> Never {
        print(what)
        exit(1)
    }
}
