import Foundation

/// Open API 가 쓰는 한국 시각 기준 날짜.
public struct GameDate: Sendable, Hashable, Comparable {
    public let year: Int
    public let month: Int
    public let day: Int

    /// 이 날짜부터 과거 기록을 조회할 수 있다.
    public static let firstRecorded = GameDate(year: 2023, month: 12, day: 21)

    /// 지금 조회할 수 있는 가장 최근 기록 날짜. 전날 기록은 다음 날 02:00 부터 나온다.
    public static func latestRecorded(at now: Date) -> GameDate {
        GameDate(containing: now.addingTimeInterval(-2 * 3600)).adding(days: -1)
    }

    public init(containing instant: Date) {
        let parts = Self.calendar.dateComponents([.year, .month, .day], from: instant)
        self.init(year: parts.year!, month: parts.month!, day: parts.day!)
    }

    private init(year: Int, month: Int, day: Int) {
        self.year = year
        self.month = month
        self.day = day
    }

    /// 한국 시각으로 이 날짜가 시작하는 때.
    public var start: Date {
        Self.calendar.date(from: DateComponents(year: year, month: month, day: day))!
    }

    public func adding(days: Int) -> GameDate {
        GameDate(containing: Self.calendar.date(byAdding: .day, value: days, to: start)!)
    }

    public static func < (lhs: GameDate, rhs: GameDate) -> Bool {
        (lhs.year, lhs.month, lhs.day) < (rhs.year, rhs.month, rhs.day)
    }

    public static let calendar: Calendar = {
        var calendar = Calendar(identifier: .gregorian)
        calendar.timeZone = TimeZone(secondsFromGMT: 9 * 3600)!
        return calendar
    }()
}

extension GameDate: LosslessStringConvertible {
    /// `2026-12-22` 형식. 달력에 없는 날짜는 nil.
    public init?(_ text: String) {
        let parts = text.split(separator: "-", omittingEmptySubsequences: false)
        guard parts.map(\.count) == [4, 2, 2],
              let year = Int(parts[0]), let month = Int(parts[1]), let day = Int(parts[2])
        else { return nil }
        self.init(year: year, month: month, day: day)
        guard adding(days: 0) == self else { return nil }
    }

    public var description: String { String(format: "%04d-%02d-%02d", year, month, day) }
}
