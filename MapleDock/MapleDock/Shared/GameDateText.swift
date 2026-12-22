import Foundation
import MapleDockCore

extension GameDate {
    /// 26.12.21
    var shortText: String { "\(year % 100).\(month).\(day)" }

    /// 2026년 12월 21일 (월)
    var longText: String {
        let weekday = Self.calendar.component(.weekday, from: start)
        return "\(year)년 \(month)월 \(day)일 (\(["일", "월", "화", "수", "목", "금", "토"][weekday - 1]))"
    }
}
