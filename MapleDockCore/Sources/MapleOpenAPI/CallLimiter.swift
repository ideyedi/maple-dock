import Foundation
import MapleModels

public struct CallLimits: Sendable, Equatable {
    public let perSecond: Int
    public let perDay: Int

    /// 개발 단계 키의 한도.
    public static let development = CallLimits(perSecond: 5, perDay: 1000)

    public init(perSecond: Int, perDay: Int) {
        self.perSecond = max(1, perSecond)
        self.perDay = max(0, perDay)
    }
}

/// 호출의 급한 정도.
public enum CallPriority: Sendable {
    /// 사용자가 바로 결과를 기다린다.
    case userInitiated
    /// 한꺼번에 많이 부른다. 하루 한도를 다 쓰지 않고 바로 볼 때 쓸 몫을 남긴다.
    case background
}

/// 모든 요청이 지나는 제한기. 입력한 초당·일일 한도를 넘지 않게 한다.
public actor CallLimiter {
    private var limits: CallLimits
    private let usageStore: any CallUsageStore
    private let now: @Sendable () -> Date
    private let clock = ContinuousClock()
    private var nextSlot: ContinuousClock.Instant?

    public init(
        limits: CallLimits,
        usageStore: any CallUsageStore,
        now: @escaping @Sendable () -> Date = { Date() }
    ) {
        self.limits = limits
        self.usageStore = usageStore
        self.now = now
    }

    public func update(_ limits: CallLimits) {
        self.limits = limits
    }

    public var usedToday: Int { usageToday.count }

    /// 보낼 차례가 될 때까지 기다린다. 기다리다 취소돼도 쓴 횟수로 남겨 한도를 넘는 쪽으로 틀리지 않게 한다.
    func acquire(_ priority: CallPriority = .userInitiated) async throws {
        var usage = usageToday
        let reserved = priority == .background ? min(30, limits.perDay / 10) : 0
        guard usage.count < limits.perDay - reserved else { throw OpenAPIError.dailyLimitReached }
        usage.count += 1
        usageStore.save(usage)

        // 서버가 1초를 어떻게 끊는지 알려져 있지 않아 몰아 보내지 않고 고르게 띄운다.
        let slot = max(clock.now, nextSlot ?? clock.now)
        nextSlot = slot + .seconds(1) / limits.perSecond
        try await clock.sleep(until: slot)
    }

    // 일일 한도가 초기화되는 시각은 문서에 없다. 한국 자정으로 보고 세며, 어긋나면 서버의 429 가 기준이다.
    private var usageToday: DailyUsage {
        let today = GameDate(containing: now())
        guard let saved = usageStore.load(), saved.day == today else { return DailyUsage(day: today, count: 0) }
        return saved
    }
}
