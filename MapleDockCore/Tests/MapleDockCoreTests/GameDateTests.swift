import Foundation
import Testing
@testable import MapleDockCore

struct GameDateTests {
    private func instant(_ text: String) throws -> Date {
        try Date(text, strategy: .iso8601)
    }

    @Test func 전날_기록은_새벽_2시부터() throws {
        #expect(GameDate.latestRecorded(at: try instant("2026-12-22T01:59:59+09:00")).description == "2026-12-20")
        #expect(GameDate.latestRecorded(at: try instant("2026-12-22T02:00:00+09:00")).description == "2026-12-21")
    }

    @Test func 한국_날짜로_본다() throws {
        #expect(GameDate(containing: try instant("2026-12-21T15:00:00Z")).description == "2026-12-22")
    }

    @Test func 달을_넘어_더하고_뺀다() throws {
        #expect(try #require(GameDate("2024-03-01")).adding(days: -1).description == "2024-02-29")
        #expect(try #require(GameDate("2026-12-31")).adding(days: 1).description == "2027-01-01")
    }

    @Test(arguments: ["2026-02-30", "2026-13-01", "2026-1-01", "20261222", ""])
    func 잘못된_날짜는_받지_않는다(text: String) {
        #expect(GameDate(text) == nil)
    }
}
