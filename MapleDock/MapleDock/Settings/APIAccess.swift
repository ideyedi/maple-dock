import Foundation
import MapleOpenAPI
import Observation

/// API 키와 호출 한도. 키가 있을 때만 클라이언트가 생긴다.
@Observable
final class APIAccess {
    enum KeyState {
        case loading, missing, ready
        /// 키체인을 읽지 못했다.
        case unavailable
    }

    private(set) var keyState = KeyState.loading
    private(set) var client: OpenAPIClient?
    private(set) var limits: CallLimits
    /// 키를 새로 저장할 때마다 바뀐다.
    private(set) var keyRevision = 0

    private let keyStore: any APIKeyStore
    private let limiter: CallLimiter
    private let defaults: UserDefaults

    init(keyStore: any APIKeyStore, usageStore: any CallUsageStore, defaults: UserDefaults = .standard) {
        let limits = Self.savedLimits(in: defaults)
        self.keyStore = keyStore
        self.limits = limits
        self.defaults = defaults
        limiter = CallLimiter(limits: limits, usageStore: usageStore)
    }

    func load() async {
        do {
            use(try await keyStore.load())
        } catch {
            keyState = .unavailable
        }
    }

    func save(_ key: APIKey) async throws {
        try await keyStore.save(key)
        use(key)
        keyRevision += 1
    }

    func deleteKey() async throws {
        try await keyStore.delete()
        use(nil)
    }

    func apply(_ limits: CallLimits) async {
        self.limits = limits
        defaults.set(limits.perSecond, forKey: Self.perSecondKey)
        defaults.set(limits.perDay, forKey: Self.perDayKey)
        await limiter.update(limits)
    }

    func usedToday() async -> Int { await limiter.usedToday }

    private func use(_ key: APIKey?) {
        client?.revoke()
        client = key.map { OpenAPIClient(apiKey: $0, limiter: limiter) }
        keyState = key == nil ? .missing : .ready
    }

    private static let perSecondKey = "openapi.limit.perSecond"
    private static let perDayKey = "openapi.limit.perDay"

    private static func savedLimits(in defaults: UserDefaults) -> CallLimits {
        guard let perSecond = defaults.object(forKey: perSecondKey) as? Int,
              let perDay = defaults.object(forKey: perDayKey) as? Int
        else { return .development }
        return CallLimits(perSecond: perSecond, perDay: perDay)
    }
}
