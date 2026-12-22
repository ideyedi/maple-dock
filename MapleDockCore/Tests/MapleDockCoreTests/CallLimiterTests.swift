import Foundation
import Synchronization
import Testing
@testable import MapleDockCore

final class MemoryUsageStore: CallUsageStore {
    private let usage = Mutex<DailyUsage?>(nil)
    func load() -> DailyUsage? { usage.withLock { $0 } }
    func save(_ usage: DailyUsage) { self.usage.withLock { $0 = usage } }
}

struct CallLimiterTests {
    @Test func 동시에_불러도_간격을_띄운다() async throws {
        let limiter = CallLimiter(limits: CallLimits(perSecond: 20, perDay: 100), usageStore: MemoryUsageStore())
        let elapsed = try await ContinuousClock().measure {
            try await withThrowingTaskGroup(of: Void.self) { group in
                for _ in 0..<5 { group.addTask { try await limiter.acquire() } }
                try await group.waitForAll()
            }
        }
        #expect(elapsed >= .milliseconds(200))
        #expect(await limiter.usedToday == 5)
    }

    @Test func 일일_한도에서_멈추고_다음_날_다시_센다() async throws {
        let now = Mutex(try Date("2026-12-22T23:59:00+09:00", strategy: .iso8601))
        let limiter = CallLimiter(
            limits: CallLimits(perSecond: 1000, perDay: 2),
            usageStore: MemoryUsageStore(),
            now: { now.withLock { $0 } }
        )
        try await limiter.acquire()
        try await limiter.acquire()
        await #expect(throws: OpenAPIError.dailyLimitReached) { try await limiter.acquire() }

        now.withLock { $0 += 60 }
        try await limiter.acquire()
        #expect(await limiter.usedToday == 1)
    }

    @Test func 한꺼번에_부를_때는_바로_볼_몫을_남긴다() async throws {
        let limiter = CallLimiter(limits: CallLimits(perSecond: 1000, perDay: 20), usageStore: MemoryUsageStore())
        for _ in 0..<18 { try await limiter.acquire(.background) }
        await #expect(throws: OpenAPIError.dailyLimitReached) { try await limiter.acquire(.background) }
        try await limiter.acquire()
        #expect(await limiter.usedToday == 19)
    }

    @Test func 다시_켜도_쓴_횟수가_이어진다() async throws {
        let suite = "MapleDockCoreTests.\(UUID().uuidString)"
        defer { UserDefaults.standard.removePersistentDomain(forName: suite) }
        let limits = CallLimits(perSecond: 1000, perDay: 10)
        try await CallLimiter(limits: limits, usageStore: UserDefaultsCallUsageStore(suiteName: suite)).acquire()
        let reopened = CallLimiter(limits: limits, usageStore: UserDefaultsCallUsageStore(suiteName: suite))
        #expect(await reopened.usedToday == 1)
    }
}
