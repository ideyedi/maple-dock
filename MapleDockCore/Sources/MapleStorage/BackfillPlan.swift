import Foundation
import MapleModels

/// 비어 있는 과거 기록. 최근 날짜부터 채운다.
public struct BackfillPlan: Sendable, Equatable {
    public let days: [GameDate]
    /// 다 채우는 데 드는 호출 횟수.
    public let callCount: Int
}

extension SnapshotStore {
    private static let backfilled = [
        CharacterResource.basic.name, CharacterResource.stat.name, CharacterResource.itemEquipment.name,
    ]

    static let absentTable = """
        CREATE TABLE IF NOT EXISTS absent (
            ocid TEXT NOT NULL, date TEXT NOT NULL, PRIMARY KEY (ocid, date)
        )
        """

    /// 서버에 기록이 없는 날로 적어 두어 다시 부르지 않게 한다.
    package func markAbsent(ocid: String, on date: GameDate) throws {
        try database.execute("INSERT OR IGNORE INTO absent (ocid, date) VALUES (?, ?)", [.text(ocid), .text(date.description)])
    }

    public func backfillPlan(ocid: String, from first: GameDate, through last: GameDate) throws -> BackfillPlan {
        let marks = Self.backfilled.map { _ in "?" }.joined(separator: ", ")
        let saved = Dictionary(
            uniqueKeysWithValues: try database.rows(
                "SELECT date, COUNT(*) FROM record WHERE ocid = ? AND resource IN (\(marks)) GROUP BY date",
                [.text(ocid)] + Self.backfilled.map { .text($0) }
            ) { (SQLiteDatabase.text($0, 0), SQLiteDatabase.integer($0, 1)) }
        )
        let absent = Set(try database.rows("SELECT date FROM absent WHERE ocid = ?", [.text(ocid)]) {
            SQLiteDatabase.text($0, 0)
        })
        var days: [GameDate] = []
        var callCount = 0
        var day = last
        while day >= first {
            let missing = Self.backfilled.count - saved[day.description, default: 0]
            if missing > 0, !absent.contains(day.description) {
                days.append(day)
                callCount += missing
            }
            day = day.adding(days: -1)
        }
        return BackfillPlan(days: days, callCount: callCount)
    }
}
