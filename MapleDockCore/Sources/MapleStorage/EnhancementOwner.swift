import Foundation
import MapleModels

/// 계정을 구분하기 전에 받은 강화 기록 다루기. 이런 기록은 `account` 가 비어 있고, 어느 계정의 통계에도 넣지 않는다.
extension SnapshotStore {
    /// 계정 구분이 없던 표를 새 표로 옮긴다. 내용은 그대로 두고 계정만 비워 둔다.
    static func separateEnhancementsByAccount(in database: SQLiteDatabase) throws {
        let tables = [
            ("enhancement_page", enhancementPageTable, "kind, date, page, body"),
            ("starforce_try", starforceTable, "id, date, character, before, after, destroyed, scroll"),
            ("potential_try", potentialTable, "kind, id, date, character, source, grade_up"),
        ]
        try database.transaction {
            for (name, definition, columns) in tables {
                let info = try database.rows("SELECT name FROM pragma_table_info('\(name)')") { SQLiteDatabase.text($0, 0) }
                guard !info.isEmpty, !info.contains("account") else { continue }
                try database.execute("ALTER TABLE \(name) RENAME TO \(name)_old")
                try database.execute(definition)
                try database.execute("INSERT INTO \(name) (\(columns)) SELECT \(columns) FROM \(name)_old")
                try database.execute("DROP TABLE \(name)_old")
            }
        }
    }

    package func hasUnownedEnhancements() throws -> Bool {
        try database.firstRow("SELECT 1 FROM enhancement_page WHERE account = '' LIMIT 1", []) { _ in true } ?? false
    }

    /// 하루치는 한 계정에서 한 번에 받은 것이다. 그날 강화한 캐릭터가 이 계정에 있으면 그날의 기록을 모두 옮긴다.
    /// 강화가 없던 날처럼 주인을 알 수 없는 것은 그대로 둔다. 그날은 다시 받으면 된다.
    package func claimEnhancements(for account: AccountID, characters: [String]) throws {
        let names = String(decoding: try JSONEncoder().encode(characters), as: UTF8.self)
        try database.transaction {
            for kind in EnhancementKind.allCases {
                let table = kind == .starforce ? "starforce_try" : "potential_try"
                let sameKind = kind == .starforce ? "" : " AND kind = '\(kind.rawValue)'"
                let days = try database.rows(
                    "SELECT DISTINCT date FROM \(table) WHERE account = ''\(sameKind) AND character IN (SELECT value FROM json_each(?))",
                    [.text(names)]
                ) { SQLiteDatabase.text($0, 0) }
                for day in days {
                    let values: [SQLiteDatabase.Value] = [.text(account.ouid), .text(day)]
                    try database.execute("UPDATE OR IGNORE \(table) SET account = ? WHERE account = '' AND date = ?\(sameKind)", values)
                    try database.execute(
                        "UPDATE OR IGNORE enhancement_page SET account = ? WHERE account = '' AND date = ? AND kind = '\(kind.rawValue)'",
                        values
                    )
                }
            }
        }
    }
}
