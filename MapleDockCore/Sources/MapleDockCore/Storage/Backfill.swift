import Foundation

/// 비어 있는 과거 기록. 최근 날짜부터 채운다.
public struct BackfillPlan: Sendable, Equatable {
    public let days: [GameDate]
    /// 다 채우는 데 드는 호출 횟수.
    public let callCount: Int
}

public struct BackfillProgress: Sendable, Equatable {
    /// 지나온 날짜 수. 건너뛴 날도 들어간다.
    public internal(set) var finished = 0
    /// 서버가 그날의 기록을 주지 않아 건너뛴 날짜 수.
    public internal(set) var skipped = 0

    public init() {}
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
    func markAbsent(ocid: String, on date: GameDate) throws {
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

extension SnapshotLoader {
    /// 하루씩 채운다. 그날의 기록만 없는 오류는 건너뛰고, 한도 초과처럼 계속해도 소용없는 오류는 던진다.
    ///
    /// 받은 날은 바로 저장되므로 중간에 멈춰도 다음에 남은 날부터 이어진다.
    public func backfill(
        _ plan: BackfillPlan,
        ocid: String,
        today: GameDate = GameDate(containing: Date()),
        onProgress: @Sendable (BackfillProgress) async -> Void
    ) async throws {
        var progress = BackfillProgress()
        for day in plan.days {
            try Task.checkCancellation()
            do {
                try await loadRecord(.basic, ocid: ocid, on: day, priority: .background)
                try await loadRecord(.stat, ocid: ocid, on: day, priority: .background)
                try await loadRecord(.itemEquipment, ocid: ocid, on: day, priority: .background)
            } catch OpenAPIError.invalidParameter {
                progress.skipped += 1
                try await markAbsent(ocid: ocid, on: day)
            } catch OpenAPIError.dataNotReady {
                progress.skipped += 1
                // 갓 지난 날은 곧 준비될 수 있다. 일주일이 지나도 없으면 없는 날로 본다.
                if day < today.adding(days: -7) { try await markAbsent(ocid: ocid, on: day) }
            }
            progress.finished += 1
            await onProgress(progress)
        }
    }
}
