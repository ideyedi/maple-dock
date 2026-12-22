import Foundation
import MapleModels

public struct DailyUsage: Sendable, Equatable {
    public let day: GameDate
    public var count: Int
}

/// 앱을 껐다 켜도 그날 쓴 횟수가 이어지게 한다.
public protocol CallUsageStore: Sendable {
    func load() -> DailyUsage?
    func save(_ usage: DailyUsage)
}

public struct UserDefaultsCallUsageStore: CallUsageStore {
    private static let key = "openapi.dailyUsage"
    private let suiteName: String?

    public init(suiteName: String? = nil) {
        self.suiteName = suiteName
    }

    // UserDefaults 는 Sendable 이 아니라 이름만 들고 있다가 그때 연다.
    private var defaults: UserDefaults { suiteName.flatMap(UserDefaults.init(suiteName:)) ?? .standard }

    public func load() -> DailyUsage? {
        guard let saved = defaults.dictionary(forKey: Self.key),
              let day = (saved["day"] as? String).flatMap(GameDate.init(_:)),
              let count = saved["count"] as? Int
        else { return nil }
        return DailyUsage(day: day, count: count)
    }

    public func save(_ usage: DailyUsage) {
        defaults.set(["day": usage.day.description, "count": usage.count], forKey: Self.key)
    }
}
