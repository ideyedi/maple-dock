import Foundation
import MapleModels

/// 하루의 기록과, 바로 앞 기록에서 달라진 것.
public struct DayLog: Sendable, Equatable, Identifiable {
    public let record: DailyRecord
    /// 견준 앞 기록. 첫 기록이면 nil. 빈 날이 있으면 전날이 아닐 수 있다.
    public let previous: DailyRecord?
    public let gear: [GearChange]

    public var id: GameDate { record.date }
}

extension SnapshotStore {
    /// 저장된 모든 날의 변화를 최근 날짜부터 읽는다. 서버를 부르지 않는다.
    public func dayLogs(ocid: String) throws -> [DayLog] {
        let records = try history(ocid: ocid, from: .firstRecorded)
        let gear = Dictionary(
            uniqueKeysWithValues: try database.rows("SELECT date, gear FROM daily WHERE ocid = ? AND gear IS NOT NULL", [.text(ocid)]) {
                (SQLiteDatabase.text($0, 0), SQLiteDatabase.blob($0, 1))
            }
        )
        var logs: [DayLog] = []
        var previous: DailyRecord?
        var lastGear: (stored: Data, items: [GearItem])?
        for record in records {
            var changes: [GearChange] = []
            // 장비가 그대로인 날이 대부분이라, 저장한 값이 같으면 풀지 않는다.
            if let stored = gear[record.date.description], stored != lastGear?.stored {
                let items = try JSONDecoder().decode([GearItem].self, from: stored)
                if let last = lastGear { changes = GearChange.between(last.items, items) }
                lastGear = (stored, items)
            }
            logs.append(DayLog(record: record, previous: previous, gear: changes))
            previous = record
        }
        return logs.reversed()
    }

    /// 그날의 기록. 서버가 값을 비워 보냈으면 nil.
    public func recordIfComplete<Response>(
        _ resource: CharacterResource<Response>,
        ocid: String,
        on date: GameDate
    ) throws -> Response? {
        do {
            return try record(resource, ocid: ocid, on: date)
        } catch is DecodingError {
            return nil
        }
    }
}
