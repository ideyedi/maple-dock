import Foundation
import MapleModels

/// 오늘 받지 않은 최신 값 하나.
package struct OutdatedLatest: Sendable, Equatable {
    package let ocid: String
    package let kind: CharacterResourceKind

    package init(ocid: String, kind: CharacterResourceKind) {
        self.ocid = ocid
        self.kind = kind
    }
}

extension SnapshotStore {
    /// 받지 못한 날을 적는 열을 더한다. 최신 값을 덮어쓰면 함께 비워진다.
    static func addRefreshFailureDate(in database: SQLiteDatabase) throws {
        let columns = try database.rows("SELECT name FROM pragma_table_info('latest')") { SQLiteDatabase.text($0, 0) }
        guard !columns.contains("failed") else { return }
        try database.execute("ALTER TABLE latest ADD COLUMN failed TEXT")
    }

    /// 저장해 둔 최신 값 중 받은 날이 `today` 가 아닌 것을 오래된 것부터 고른다. 오늘 받지 못한 것은 뺀다.
    ///
    /// 받은 시각만 보므로 숨기거나 목록에서 뺀 캐릭터도 들어가고, 한 번도 조회하지 않은 것은 들어가지 않는다.
    package func outdatedLatest(today: GameDate) throws -> [OutdatedLatest] {
        try database.rows(
            """
            SELECT ocid, resource FROM latest WHERE (fetched_at < ? OR fetched_at >= ?) AND failed IS NOT ?
            ORDER BY fetched_at, ocid, resource
            """,
            [
                .real(today.start.timeIntervalSince1970), .real(today.adding(days: 1).start.timeIntervalSince1970),
                .text(today.description),
            ]
        ) { (SQLiteDatabase.text($0, 0), SQLiteDatabase.text($0, 1)) }
            .compactMap { ocid, name in CharacterResourceKind(name: name).map { OutdatedLatest(ocid: ocid, kind: $0) } }
    }

    /// 이 값은 오늘 받지 못했다고 적어, 같은 날 다시 켜도 부르지 않게 한다.
    package func markRefreshFailed(_ item: OutdatedLatest, on today: GameDate) throws {
        try database.execute(
            "UPDATE latest SET failed = ? WHERE ocid = ? AND resource = ?",
            [.text(today.description), .text(item.ocid), .text(item.kind.name)]
        )
    }

    /// 이 캐릭터의 값은 모두 오늘 받지 못했다고 적는다.
    package func markRefreshFailed(ocid: String, on today: GameDate) throws {
        try database.execute("UPDATE latest SET failed = ? WHERE ocid = ?", [.text(today.description), .text(ocid)])
    }
}
